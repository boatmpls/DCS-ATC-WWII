-- ============================================================================
-- DcsAtcWarbirdsWing.lua — 1944 USAAF Ground Crew (Crew Chief) Dispatcher
-- ============================================================================
-- Loaded automatically at the end of Saved Games\DCS\Scripts\DcsAtc\DcsAtcWing.lua.
-- Runs in the DCS main simulation Lua state where RadioCommandDialogsPanel lives.
-- Executes Ground Crew commands (Rearm & Refuel, Request Repair, Wheel Chocks,
-- Ground Power) natively and menu-free (VAICOM-style, zero F-keys, 100% IC-safe).
-- Polls %TMP%\DcsAtc-WarbirdsCrew.txt every 0.3 seconds.
-- ============================================================================

do
  local tmp = os.getenv('TMP') or os.getenv('TEMP') or ''
  local crewFile = tmp .. '\\DcsAtc-WarbirdsCrew.txt'

  local function getSub(it)
    if not it then return nil end
    if it.submenu then return it.submenu end
    if it.getSubmenu then
      local ok, s = pcall(it.getSubmenu, it)
      if ok then return s end
    end
    return nil
  end

  local function execPath(path)
    local p = {}
    for _, x in ipairs(path) do
      if x.command and x.command.perform then
        x.command:perform(p)
        p = {}
      end
      if x.parameter ~= nil then
        p[#p + 1] = x.parameter
      elseif x.parameters then
        for _, v in ipairs(x.parameters) do
          p[#p + 1] = v
        end
      end
    end
  end

  local function nameMatches(name, patterns)
    if not name then return false end
    local low = tostring(name):lower()
    for _, pat in ipairs(patterns) do
      if low:find(pat, 1, true) then return true end
    end
    return false
  end

  local function findGroundCrewRoot(root)
    local sub = getSub(root)
    if not sub or not sub.items then return nil end
    -- Prefer matching by name ("Ground Crew" / "Bodenpersonal"), fallback to parameter == 8
    for _, it in pairs(sub.items) do
      if nameMatches(it.name, { 'ground crew', 'bodenpersonal', 'equipage au sol' }) then
        return it
      end
    end
    for _, it in pairs(sub.items) do
      if it.parameter == 8 then
        return it
      end
    end
    return nil
  end

  local function findItemRecursive(menu, patterns, depth, path)
    if not menu or not menu.items or depth > 5 then return false end
    for _, it in pairs(menu.items) do
      path[depth] = it
      if nameMatches(it.name, patterns) and it.command then
        return true
      end
      local sub = getSub(it)
      if sub and findItemRecursive(sub, patterns, depth + 1, path) then
        return true
      end
    end
    path[depth] = nil
    return false
  end

  local function findTwoStep(menu, parentPats, childPats, path)
    if not menu or not menu.items then return false end
    for _, it in pairs(menu.items) do
      if nameMatches(it.name, parentPats) then
        path[2] = it
        local sub = getSub(it)
        if sub and sub.items then
          for _, ch in pairs(sub.items) do
            if nameMatches(ch.name, childPats) then
              path[3] = ch
              return true
            end
          end
        end
        path[2] = nil
      end
    end
    return false
  end

  local function findByMsgId(menu, msgName, wantParam, depth, path)
    local M = rawget(_G, 'Message')
    local id = M and M[msgName]
    if not id or not menu or not menu.items or depth > 5 then return false end
    for _, it in pairs(menu.items) do
      path[depth] = it
      local c = it.command
      if c and (c.command == id or (c.sendMessage and c.sendMessage.command == id)) then
        if wantParam == nil or it.parameter == wantParam or (it.parameters and it.parameters[1] == wantParam) then
          return true
        end
      end
      local sub = getSub(it)
      if sub and findByMsgId(sub, msgName, wantParam, depth + 1, path) then
        return true
      end
    end
    path[depth] = nil
    return false
  end

  local function runGroundCrew(action)
    local P = package.loaded['RadioCommandDialogsPanel'] or rawget(_G, 'RadioCommandDialogsPanel')
    local root = P and P.getDataParameter and P.getDataParameter('rootItem')
    if not root then return 'no radio menu' end

    local gc = findGroundCrewRoot(root)
    if not gc then return 'no ground crew menu' end
    local gcSub = getSub(gc)
    if not gcSub then return 'empty ground crew menu' end

    local path = { gc }
    local found = false

    if action == 'rearm' then
      found = findItemRecursive(gcSub, { 'rearm', 'refuel', 'aufmunition', 'ravitaill' }, 2, path)
           or findByMsgId(gcSub, 'wMsgLeaderGroundRearming', nil, 2, path)
    elseif action == 'repair' then
      found = findItemRecursive(gcSub, { 'repair', 'reparatur', 'reparer' }, 2, path)
           or findByMsgId(gcSub, 'wMsgLeaderGroundRequestRepair', nil, 2, path)
    elseif action == 'chocks_on' then
      found = findTwoStep(gcSub, { 'chock', 'keil', 'cale' }, { 'place', 'anleg', 'mettre' }, path)
           or findByMsgId(gcSub, 'wMsgLeaderGroundToggleWheelChocks', true, 2, path)
    elseif action == 'chocks_off' then
      found = findTwoStep(gcSub, { 'chock', 'keil', 'cale' }, { 'remove', 'entfern', 'enlev' }, path)
           or findByMsgId(gcSub, 'wMsgLeaderGroundToggleWheelChocks', false, 2, path)
    elseif action == 'power_on' then
      found = findTwoStep(gcSub, { 'electric', 'power', 'strom' }, { 'on', 'ein', 'allum' }, path)
           or findByMsgId(gcSub, 'wMsgLeaderGroundToggleElecPower', true, 2, path)
    elseif action == 'power_off' then
      found = findTwoStep(gcSub, { 'electric', 'power', 'strom' }, { 'off', 'aus', 'couper' }, path)
           or findByMsgId(gcSub, 'wMsgLeaderGroundToggleElecPower', false, 2, path)
    end

    if found then
      execPath(path)
      return 'ok'
    end
    return 'action not found: ' .. tostring(action)
  end

  local function crewPoll()
    local h = io.open(crewFile, 'r')
    if not h then return end
    local text = (h:read('*a') or ''):match('^%s*(.-)%s*$')
    h:close()
    os.remove(crewFile)
    if text and text ~= '' then
      pcall(runGroundCrew, text)
    end
  end

  local ref
  local function armCrew()
    pcall(timer.removeFunction, ref)
    ref = timer.scheduleFunction(function()
      pcall(crewPoll)
      return timer.getTime() + 0.3
    end, nil, timer.getTime() + 1.2)
  end

  local prevAfter = afterStart
  function afterStart(...)
    if prevAfter then prevAfter(...) end
    pcall(armCrew)
  end
  pcall(armCrew)
end
