-- ============================================================================
-- DCS-ATC Warbirds Mode (DcsAtcWarbirds.lua) — 1944 USAAF Edition
-- ============================================================================
-- Standalone WWII Combat Aviation extension for DCS-ATC.
-- Loaded automatically at the end of DcsAtcMission.lua.
-- Safe by design:
--   1. Only activates on WWII maps (Normandy, TheChannel, MarianasWWII) or when
--      a player is flying a WWII warbird (P-51, P-47, Spitfire, Bf-109, FW-190,
--      Mosquito, F4U, I-16, C-47). Completely inert in modern jet missions.
--   2. Every function is wrapped in pcall() so it can never disrupt DCS World,
--      DCS-ATC, SRS, or any other mod.
--   3. Deleting this file returns DCS-ATC mission scripting to 100% stock.
-- ============================================================================

do
  local WARBIRD_TYPES = {
    ["P-51D"] = true, ["P-51D-30-NA"] = true, ["TF-51D"] = true,
    ["SpitfireLFMkIX"] = true, ["SpitfireLFMkIXCW"] = true,
    ["Bf-109K-4"] = true, ["FW-190D9"] = true, ["FW-190A8"] = true,
    ["MosquitoFBMkVI"] = true,
    ["P-47D-30"] = true, ["P-47D-30bl1"] = true, ["P-47D-40"] = true,
    ["I-16"] = true, ["F4U-1D"] = true, ["F4U-1D_CW"] = true,
    ["C-47"] = true, ["A-20G"] = true, ["B-17G"] = true, ["Ju-88A4"] = true,
  }

  local WWII_THEATRES = {
    ["Normandy"] = true,
    ["TheChannel"] = true,
    ["MarianasWWII"] = true,
    ["MarianaIslandsWWII"] = true,
  }

  local function isWarbirdType(typeName)
    if not typeName then return false end
    if WARBIRD_TYPES[typeName] then return true end
    return typeName:match("^(P%-51|TF%-51|P%-47|F4U|Bf%-109|FW%-190|Spitfire|I%-16|Mosquito|C%-47)") ~= nil
  end

  local wwiiCached = nil
  local wwiiCheckAt = -100

  local function isWwiiActive()
    if wwiiCached == true then return true end
    local now = (timer and timer.getTime) and timer.getTime() or 0
    if wwiiCached == false and (now - wwiiCheckAt) < 10.0 then return false end
    wwiiCheckAt = now
    local ok, res = pcall(function()
      local th = tostring(env and env.mission and env.mission.theatre or "")
      if WWII_THEATRES[th] then return true end
      for _, side in ipairs({ coalition.side.BLUE, coalition.side.RED }) do
        for _, g in ipairs(coalition.getGroups(side, Group.Category.AIRPLANE) or {}) do
          for _, u in ipairs(g:getUnits() or {}) do
            if u and u:isExist() and u:getPlayerName() and isWarbirdType(u:getTypeName()) then
              return true
            end
          end
        end
      end
      return false
    end)
    wwiiCached = (ok and res) or false
    return wwiiCached
  end

  -- --------------------------------------------------------------------------
  -- 1. Automated VFR Enforcement & 1944 Coastal GCI Radar Chain Hooks
  -- --------------------------------------------------------------------------
  DCSATC_WARBIRDS_WEATHER = function(v, ceil)
    if isWwiiActive() then
      return math.max(tonumber(v) or 80000, 5000), 0
    end
    return v, ceil
  end

  -- Suppress per-barrel S_EVENT_SHOOTING_START ("X;guns") disk spam & modern "guns."
  -- wingman chatter in WWII furballs (completely inert on modern jet maps/missions).
  DCSATC_WARBIRDS_SKIP_GUNS = function()
    return isWwiiActive()
  end

  local wcDeadRadars = {}
  local wcRadarsAlive, wcRadarsTotal = nil, nil
  local wcPlayerUnitName = nil
  local wcMaydayLogged = {}

  -- 1944 Chain Home / Normandy Coastal GCI Radar & Observer Corps:
  -- Ensures Fighter Control (Channel C) detects all airborne hostile aircraft
  -- above ~300 ft AGL (90 m) on WWII maps even when no EWR/AWACS unit is placed
  -- in the Mission Editor. Completely inert on modern maps / modern jets.
  -- When running a Warclock 1944 mission and all friendly coastal radars are
  -- knocked out, gracefully degrades to ~25 NM Observer Corps visual plots!
  DCSATC_WARBIRDS_GCI = function(D, cleanFn)
    pcall(function()
      if not isWwiiActive() or type(D) ~= "table" then return end
      local clean = cleanFn or function(s) return tostring(s or ""):gsub("[;\r\n]", " ") end

      local existing = {}
      local hasR = {}
      for _, line in ipairs(D) do
        existing[line] = true
        local rs = tostring(line):match("^R;(%d+)$")
        if rs then hasR[tonumber(rs)] = true end
      end

      local observerRangeSq = 46300 * 46300
      local friendlyAfs = nil
      local function nearFriendlyField(side, pt)
        if not friendlyAfs then
          friendlyAfs = {}
          for _, ab in ipairs(coalition.getAirbases(side) or {}) do
            if ab and ab:isExist() then
              local ap = ab:getPoint()
              if ap then friendlyAfs[#friendlyAfs + 1] = ap end
            end
          end
        end
        for _, ap in ipairs(friendlyAfs) do
          local dx, dz = pt.x - ap.x, pt.z - ap.z
          if (dx * dx + dz * dz) <= observerRangeSq then return true end
        end
        return false
      end

      for side = 1, 2 do
        local enemySide = 3 - side
        local wcObserverOnly = (type(DCSCAMP_ATC) == "table" and tonumber(DCSCAMP_ATC.side) == side
          and (tonumber(wcRadarsTotal or DCSCAMP_ATC.radarsTotal) or 0) > 0
          and (tonumber(wcRadarsAlive or DCSCAMP_ATC.radarsAlive) or 0) == 0)
        friendlyAfs = nil
        if not hasR[side] then
          D[#D + 1] = "R;" .. side
          hasR[side] = true
        end
        for _, cat in ipairs({ Group.Category.AIRPLANE, Group.Category.HELICOPTER }) do
          for _, g in ipairs(coalition.getGroups(enemySide, cat) or {}) do
            for _, u in ipairs(g:getUnits() or {}) do
              if u and u:isExist() and u:inAir() then
                local pt = u:getPoint()
                local visible = true
                if wcObserverOnly and pt then
                  visible = nearFriendlyField(side, pt)
                end
                if visible then
                  -- Fast path: on Normandy/Channel/Marianas max terrain is <450m, so >900m MSL is guaranteed >=90m AGL
                  -- without invoking a DCS land.getHeight() terrain raycast on every aircraft in big furballs!
                  local agl = 500
                  if pt then
                    if pt.y > 900 then
                      agl = pt.y
                    else
                      local groundY = (land and land.getHeight) and (land.getHeight({ x = pt.x, y = pt.z }) or 0) or 0
                      agl = pt.y - groundY
                    end
                  end
                  -- 1944 coastal radar floor: ~300 ft (90 m) AGL (planes on the deck can sneak under!)
                  if agl >= 90 then
                    local uName = clean(u:getName())
                    local d1 = "D;" .. side .. ";" .. uName .. ";1"
                    local d0 = "D;" .. side .. ";" .. uName .. ";0"
                    if not existing[d1] and not existing[d0] then
                      D[#D + 1] = d1
                      existing[d1] = true
                    end
                  end
                end
              end
            end
          end
        end
      end
    end)
  end

  -- --------------------------------------------------------------------------
  -- 2. F10 Menu & In-Game VR Text Wheel — Pure 1944 USAAF Terminology
  -- --------------------------------------------------------------------------
  local F10_LABEL_MAP = {
    -- Top-level categories (zero RAF terminology)
    ["Ground"]                      = "Ground",
    ["Tower"]                       = "Tower",
    ["Approach"]                    = "Control",
    ["AWACS"]                       = "Fighter Control",
    ["Emergency"]                   = "Mayday / Emergency",
    ["Notfall"]                     = "Mayday / Emergency",

    -- Ground
    ["Request startup"]             = "Request Engine Start",
    ["Request taxi"]                = "Request Taxi",
    ["Vacated, taxi to parking"]    = "Runway Clear, Taxi to Parking",
    ["Progressive taxi"]            = "Request Taxi Instructions",
    ["Say again taxi"]              = "Say Again Taxi",
    ["Hot brakes"]                  = "Hot Brakes",

    -- Tower
    ["Ready for departure"]         = "Ready for Takeoff",
    ["Ready, closed pattern"]       = "Ready — Closed Pattern",
    ["Initial"]                     = "Initial (Overhead Break)",
    ["Overhead"]                    = "Overhead Break",
    ["Base, gear down"]             = "Base — Gear Down & Locked",
    ["Final, gear down, full stop"] = "Final — Gear Down & Locked",
    ["Base, touch and go"]          = "Base — Touch and Go",
    ["Going around"]                = "Going Around",
    ["Closed / SFO"]                = "Pattern / Dead-Stick",
    ["Request closed"]              = "Request Closed Pattern",
    ["Request departure"]           = "Clear of Pattern",
    ["Request SFO"]                 = "Practice Dead-Stick",
    ["High key"]                    = "High Key",
    ["Low key, gear down"]          = "Low Key — Gear Down & Locked",
    ["Ready, unrestricted climb"]   = "Ready — Max Climb",
    ["Ready, tactical departure"]   = "Ready — Tactical Takeoff",

    -- Control (formerly Approach)
    ["Airborne (after takeoff)"]    = "Airborne — Climbing Out",
    ["Airborne (nach Start)"]       = "Airborne — Climbing Out",
    ["Inbound for landing"]         = "Inbound — Request Pattern Entry",
    ["Inbound, pattern work"]       = "Inbound — Pattern Work",
    ["Request ILS / straight in"]   = "Request Straight-In Visual",
    ["Cancel approach"]             = "Break Off Approach",
    ["Abmelden (cancel approach)"]  = "Break Off Approach",
    ["Traffic"]                     = "Nearby Aircraft",
    ["Verkehr"]                     = "Nearby Aircraft",
    ["Traffic in sight"]            = "Aircraft in Sight",
    ["Negative contact"]            = "No Visual on Aircraft",
    ["C R P"]                       = "Position Report",
    ["Report airspeed"]             = "Report Airspeed (MPH)",
    ["Fahrt melden"]                = "Report Airspeed (MPH)",
    ["Request higher"]              = "Request Higher Altitude",
    ["Leaving the zone"]            = "Clear of Pattern",

    -- Fighter Control (formerly AWACS)
    ["Picture"]                     = "Request Tactical Picture",
    ["Bogey dope"]                  = "Request Bandit Dope",
    ["Sort"]                        = "Request Target Sort",
    ["Vector nearest airfield"]     = "Heading to Nearest Field",
    ["Vektor nächster Platz"]       = "Heading to Nearest Field",
    ["Combat"]                      = "Tactical / Combat",
    ["Gefecht"]                     = "Tactical / Combat",
    ["Committing"]                  = "Engaging Bandit",
    ["Splash"]                      = "Bandit Destroyed",
    ["Request support"]             = "Request Support",
    ["Winchester"]                  = "Out of Ammo — Returning",
    ["Bingo, RTB"]                  = "Low Fuel — Returning to Base",

    -- Emergency & General
    ["Minimum fuel"]                = "Low Fuel",
    ["Spritmangel"]                 = "Low Fuel",
    ["Hung ordnance"]               = "Hung Bombs / Rockets",
    ["Flameout, high key"]          = "Engine Out — High Key",
    ["Cancel emergency"]            = "Cancel Emergency",
    ["Notfall beenden"]             = "Cancel Emergency",
    ["QNH / weather"]               = "Altimeter & Weather",
    ["Request zone transit"]        = "Request Airspace Transit",
  }

  local F10_HIDDEN_IN_WWII = {
    ["IFR clearance"]             = true,
    ["Progressive taxi"]          = true,
    ["Say again taxi"]            = true,
    ["Hot brakes"]                = true,
    ["Airborne (after takeoff)"]  = true,
    ["Airborne (nach Start)"]     = true,
    ["Inbound for landing"]       = true,
    ["Inbound, pattern work"]     = true,
    ["Request ILS / straight in"] = true,
    ["Flight following"]          = true,
    ["Cancel approach"]           = true,
    ["Abmelden (cancel approach)"]= true,
    ["C R P"]                     = true,
    ["Report airspeed"]           = true,
    ["Fahrt melden"]              = true,
    ["Request higher"]            = true,
    ["Leaving the zone"]          = true,
    ["Request zone transit"]      = true,
    ["Ready, closed pattern"]     = true,
    ["Ready, practice approach"]  = true,
    ["Ready, unrestricted climb"] = true,
    ["Ready, tactical departure"] = true,
    ["Initial"]                   = true,
    ["Overhead"]                  = true,
    ["Base, gear down"]           = true,
    ["Final, gear down, full stop"]= true,
    ["Base, touch and go"]        = true,
    ["Closed / SFO"]              = true,
    ["Sort"]                      = true,
    ["Combat"]                    = true,
    ["Gefecht"]                   = true,
    ["Nearest tanker"]            = true,
    ["Nächster Tanker"]           = true,
    ["Fox three"]                 = true,
    ["Defending"]                 = true,
    ["Minimum fuel"]              = true,
    ["Spritmangel"]               = true,
    ["Hung ordnance"]             = true,
    ["CSAR pickup"]               = true,
    ["CSAR übernehmen"]           = true,
    ["CSAR smoke / flare"]        = true,
    ["CSAR Rauch/Leuchtkugel"]    = true,
    ["Tanker"]                    = true,
    ["Center"]                    = true,
  }

  pcall(function()
    if missionCommands and not missionCommands._warbirdsHooked then
      missionCommands._warbirdsHooked = true
      local origSub = missionCommands.addSubMenuForGroup
      local origCmd = missionCommands.addCommandForGroup
      local origRem = missionCommands.removeItemForGroup
      local towerSubByGroup = {}

      if origRem then
        missionCommands.removeItemForGroup = function(gid, path)
          if gid then towerSubByGroup[gid] = nil end
          return origRem(gid, path)
        end
      end

      if origSub then
        missionCommands.addSubMenuForGroup = function(gid, name, path)
          if isWwiiActive() and name then
            if F10_HIDDEN_IN_WWII[name] then return nil end
            if path == nil then
              -- Root ATC menu being recreated: reset cached Tower submenu
              towerSubByGroup[gid] = nil
            elseif name == "Ground" or name == "Tower" then
              -- Merge Ground and Tower into a single Tower submenu in WWII mode
              if towerSubByGroup[gid] then
                return towerSubByGroup[gid]
              end
              local res = origSub(gid, "Tower", path)
              towerSubByGroup[gid] = res
              return res
            end
            name = F10_LABEL_MAP[name] or name
          end
          return origSub(gid, name, path)
        end
      end

      if origCmd then
        missionCommands.addCommandForGroup = function(gid, name, path, fn, arg)
          if isWwiiActive() and name then
            if F10_HIDDEN_IN_WWII[name] then return nil end
            name = F10_LABEL_MAP[name] or name
          end
          return origCmd(gid, name, path, fn, arg)
        end
      end
    end
  end)

  -- --------------------------------------------------------------------------
  -- 3. Statute Miles Per Hour (MPH) Display Conversion for On-Screen Text
  -- --------------------------------------------------------------------------
  local function convertTextToMph(text)
    if type(text) ~= "string" or not isWwiiActive() then return text end
    local res = text:gsub("(%d+)%s*[Kk]nots", function(n)
      local mph = math.floor((tonumber(n) or 0) * 1.15078 + 0.5)
      return tostring(mph) .. " mph"
    end)
    res = res:gsub("(%d+)%s*[Kk][Tt][Ss]", function(n)
      local mph = math.floor((tonumber(n) or 0) * 1.15078 + 0.5)
      return tostring(mph) .. " mph"
    end)
    return res
  end

  -- --------------------------------------------------------------------------
  -- 4. Airfield Lookup & Runway Caravan Very Pistol Signal Helpers
  -- --------------------------------------------------------------------------
  local airfields = {}
  local function loadAirfields()
    pcall(function()
      for _, side in ipairs({ coalition.side.NEUTRAL, coalition.side.BLUE, coalition.side.RED }) do
        for _, ab in ipairs(coalition.getAirbases(side) or {}) do
          if ab and ab:isExist() and ab:getDesc().category == Airbase.Category.AIRDROME then
            local p = ab:getPoint()
            local name = ab:getName()
            if p and name then
              -- Attempt to get primary runway position & course for realistic caravan offset
              local rwyX, rwyZ, rwyCourse = p.x, p.z, 0
              pcall(function()
                if ab.getRunways then
                  local rwys = ab:getRunways()
                  if rwys and rwys[1] then
                    if rwys[1].position then
                      rwyX = rwys[1].position.x or p.x
                      rwyZ = rwys[1].position.z or p.z
                    end
                    rwyCourse = rwys[1].course or 0
                  end
                end
              end)
              airfields[#airfields + 1] = {
                name = name,
                key = name:lower():gsub("[%s%-_]", ""),
                x = p.x, y = p.y, z = p.z,
                rwyX = rwyX, rwyZ = rwyZ,
                rwyCourse = rwyCourse,
                ab = ab
              }
            end
          end
        end
      end
    end)
  end

  local function findAirfieldByTextOrPlayer(text)
    local lower = (text or ""):lower():gsub("[%s%-_]", "")
    for _, af in ipairs(airfields) do
      if #af.key >= 4 and lower:find(af.key, 1, true) then
        return af
      end
    end
    local best, bestD = nil, 22224
    pcall(function()
      for _, side in ipairs({ coalition.side.BLUE, coalition.side.RED }) do
        for _, g in ipairs(coalition.getGroups(side, Group.Category.AIRPLANE) or {}) do
          for _, u in ipairs(g:getUnits() or {}) do
            if u and u:isExist() and u:getPlayerName() then
              local p = u:getPoint()
              for _, af in ipairs(airfields) do
                local d = math.sqrt((p.x - af.x)^2 + (p.z - af.z)^2)
                if d < bestD then best, bestD = af, d end
              end
            end
          end
        end
      end
    end)
    return best
  end

  local FLARE = {
    GREEN  = (trigger.flareColor and trigger.flareColor.Green)  or 0,
    RED    = (trigger.flareColor and trigger.flareColor.Red)    or 1,
    WHITE  = (trigger.flareColor and trigger.flareColor.White)  or 2,
    YELLOW = (trigger.flareColor and trigger.flareColor.Yellow) or 3,
  }
  local SMOKE = {
    GREEN  = (trigger.smokeColor and trigger.smokeColor.Green)  or 0,
    RED    = (trigger.smokeColor and trigger.smokeColor.Red)    or 1,
    WHITE  = (trigger.smokeColor and trigger.smokeColor.White)  or 2,
    ORANGE = (trigger.smokeColor and trigger.smokeColor.Orange) or 3,
  }

  local lastFlareAt = {}

  -- Fires staggered Very flares from an offset position near the runway caravan
  -- with slight spatial separation, distinct azimuths, and optional initialDelay so
  -- takeoff & landing flares launch right as Tower finishes saying "green flare!"
  local function fireVeryFlareSalvo(af, color, count, withSmokeColor, initialDelay, staggerSec)
    if not af then return end
    local now = timer.getTime()
    local baseDelay = tonumber(initialDelay) or 0
    if baseDelay < 0 then baseDelay = 0 end
    local stepDelay = tonumber(staggerSec) or 1.4
    local key = af.key .. ":" .. tostring(color)
    local dedupeWin = math.max(8, baseDelay + 6)
    if lastFlareAt[key] and (now - lastFlareAt[key]) < dedupeWin then return end
    lastFlareAt[key] = now

    local cx = af.rwyX or af.x
    local cz = af.rwyZ or af.z
    local course = af.rwyCourse or 0
    -- Offset ~52m laterally off the runway side (runway caravan position)
    local sideAngle = course + (math.pi / 2)
    local caravanX = cx + math.cos(sideAngle) * 52
    local caravanZ = cz + math.sin(sideAngle) * 52
    local groundY  = land.getHeight({ x = caravanX, y = caravanZ })
    local baseDeg  = math.deg(course) % 360

    for i = 0, (count or 2) - 1 do
      -- Slight spatial offset along the caravan edge (~7m per shot) + stagger + 40 deg arc separation
      local alongOffset = (i - 0.5) * 7.0
      local shotPt = {
        x = caravanX + math.cos(course) * alongOffset,
        y = groundY + 7,
        z = caravanZ + math.sin(course) * alongOffset
      }
      local delay = baseDelay + (i * stepDelay)
      local az = (baseDeg + 25 + (i * 40)) % 360
      if delay <= 0.05 then
        pcall(trigger.action.signalFlare, shotPt, color, az)
      else
        timer.scheduleFunction(function()
          pcall(trigger.action.signalFlare, shotPt, color, az)
        end, nil, now + delay)
      end
    end

    if withSmokeColor ~= nil then
      local smokeX = caravanX - math.cos(course) * 18
      local smokeZ = caravanZ - math.sin(course) * 18
      local smokePt = { x = smokeX, y = land.getHeight({ x = smokeX, y = smokeZ }), z = smokeZ }
      pcall(trigger.action.smoke, smokePt, withSmokeColor)
    end
  end

  -- --------------------------------------------------------------------------
  -- 5. Universal Pyrotechnic Tower Flares & Single-Field Emergency Smoke
  -- --------------------------------------------------------------------------
  local emergencyActive = {}
  local activeMaydayAfKey = nil
  local activeMaydayAt = -1000
  local smokeDroppedAt = {}

  local function triggerSingleMaydayPyro(af)
    if not af then return end
    local now = timer.getTime()
    -- Lock Mayday smoke/flares strictly to ONE airfield per emergency (never pop smoke at multiple strips!)
    if activeMaydayAfKey and (now - activeMaydayAt) < 600 and activeMaydayAfKey ~= af.key then
      return
    end
    activeMaydayAfKey = af.key
    activeMaydayAt = now
    emergencyActive[af.key] = now

    -- Pop orange emergency smoke ONCE per emergency; subsequent Mayday calls fire red beacon flares only
    local wantSmoke = nil
    if not smokeDroppedAt[af.key] or (now - smokeDroppedAt[af.key]) > 600 then
      smokeDroppedAt[af.key] = now
      wantSmoke = SMOKE.ORANGE
    end
    fireVeryFlareSalvo(af, FLARE.RED, wantSmoke and 3 or 2, wantSmoke)
    if type(DCSCAMP) == "table" and DCSCAMP.token and not wcMaydayLogged[af.key] then
      wcMaydayLogged[af.key] = now
      local uTag = wcPlayerUnitName or DCSCAMP.player or "Player"
      pcall(env.info, string.format("DCSCAMP|%s|MAYDAY|%.0f|%s|%s",
        tostring(DCSCAMP.token), timer.getAbsTime(), tostring(uTag), tostring(af.name)))
    end
  end

  local function inspectAtcMessage(text)
    if not text or #text < 6 or not isWwiiActive() then return end
    local low = text:lower()

    if low:find("information ", 1, true) and low:find("zulu", 1, true) then return end
    if low:match("^atc:") or low:match("^dcs%-atc") then return end

    if low:find("cancel emergency", 1, true) or low:find("emergency cancelled", 1, true) then
      activeMaydayAfKey = nil
      return
    end

    local af = findAirfieldByTextOrPlayer(text)
    if not af then return end

    -- A. Emergency / Distress acknowledgement (strictly locked to the single active Mayday airfield)
    if low:find("emergency in progress", 1, true)
       or low:find("priority landing", 1, true)
       or low:find("state nature of emergency", 1, true)
       or (low:find("mayday", 1, true) and (low:find("roger", 1, true) or low:find("cleared", 1, true) or low:find("turn", 1, true) or low:find("proceed", 1, true)))
       or (low:find("emergency", 1, true) and low:find("runway", 1, true)) then
      triggerSingleMaydayPyro(af)
      return
    end

    -- B. Go-Around / Foul Runway / Abort (Red Very Flares)
    if low:find("go around", 1, true)
       or low:find("pull up", 1, true)
       or low:find("abort takeoff", 1, true)
       or low:find("stop immediately", 1, true)
       or low:find("runway occupied", 1, true) then
      fireVeryFlareSalvo(af, FLARE.RED, 2, nil)
      return
    end

    -- C. Landing / Takeoff / Overhead Break Clearance (Green Very Flares)
    -- Delay scaled to Tower speech duration so flares launch right as Tower says "green flare!"
    if low:find("cleared for takeoff", 1, true)
       or low:find("cleared takeoff", 1, true) then
      local isEmg = emergencyActive[af.key] and (timer.getTime() - emergencyActive[af.key] < 600)
      local speechDelay = math.max(9.0, math.min(13.5, (#text / 19.0) + 2.0))
      fireVeryFlareSalvo(af, FLARE.GREEN, isEmg and 3 or 2, isEmg and SMOKE.GREEN or nil, speechDelay, 1.5)
      return
    end

    if low:find("cleared to land", 1, true)
       or low:find("cleared touch and go", 1, true)
       or low:find("cleared for the option", 1, true)
       or low:find("cleared low approach", 1, true)
       or (low:find("join ", 1, true) and low:find("downwind", 1, true))
       or low:find("report break", 1, true) then
      local isEmg = emergencyActive[af.key] and (timer.getTime() - emergencyActive[af.key] < 600)
      local speechDelay = math.max(6.5, math.min(12.0, (#text / 19.0) + 1.5))
      fireVeryFlareSalvo(af, FLARE.GREEN, isEmg and 3 or 2, isEmg and SMOKE.GREEN or nil, speechDelay, 1.5)
      return
    end

    -- D. Continue Approach / Sequencing Caution (Yellow Very Flare)
    if low:find("continue approach", 1, true) or low:find("hold short", 1, true) then
      fireVeryFlareSalvo(af, FLARE.YELLOW, 1, nil)
    end
  end

  local function hookOutText()
    if not trigger or not trigger.action or trigger.action._warbirdsHooked then return end
    trigger.action._warbirdsHooked = true

    local origGroup = trigger.action.outTextForGroup
    if origGroup then
      trigger.action.outTextForGroup = function(gid, text, dur, clear)
        if not clear then pcall(inspectAtcMessage, text) end
        text = convertTextToMph(text)
        return origGroup(gid, text, dur, clear)
      end
    end

    local origCoal = trigger.action.outTextForCoalition
    if origCoal then
      trigger.action.outTextForCoalition = function(side, text, dur, clear)
        if not clear then pcall(inspectAtcMessage, text) end
        text = convertTextToMph(text)
        return origCoal(side, text, dur, clear)
      end
    end

    local origAll = trigger.action.outText
    if origAll then
      trigger.action.outText = function(text, dur, clear)
        if not clear then pcall(inspectAtcMessage, text) end
        text = convertTextToMph(text)
        return origAll(text, dur, clear)
      end
    end
  end

  local logPath, logPos = nil, nil
  local lastLogPollAt = -100
  local function pollAtcLog()
    pcall(function()
      local now = timer.getTime()
      if (now - lastLogPollAt) < 1.5 then return end
      lastLogPollAt = now
      if not logPath then
        local h = io.open(lfs.writedir() .. "Scripts\\DcsAtc\\DcsAtcPath.txt", "r")
        if h then
          local dir = (h:read("*a") or ""):match("^%s*(.-)%s*$")
          h:close()
          if dir ~= "" then logPath = dir .. "\\atc-log.txt" end
        end
      end
      if not logPath then return end
      local f = io.open(logPath, "r")
      if not f then return end
      local size = f:seek("end")
      if not logPos or size < logPos then
        logPos = size
        f:close()
        return
      end
      if size > logPos then
        f:seek("set", logPos)
        for line in f:lines() do
          if line:find("[TOW]", 1, true) or line:find("[APP]", 1, true) or line:find("[GRO]", 1, true) then
            pcall(inspectAtcMessage, line)
          end
        end
        logPos = f:seek()
      end
      f:close()
    end)
  end

  -- --------------------------------------------------------------------------
  -- 6. Inbound Call Window Cue (8-10 NM from Destination Field)
  -- --------------------------------------------------------------------------
  local inboundNotified = {}
  local unitFarFrom = {}
  local lastInboundTickAt = -100
  local FAR_DIST_SQ   = 22224 * 22224
  local IN_MAX_SQ     = 18520 * 18520
  local IN_MIN_SQ     = 14816 * 14816

  local function tickInboundCue()
    pcall(function()
      if not isWwiiActive() then return end
      local now = timer.getTime()
      if (now - lastInboundTickAt) < 5.0 then return end
      lastInboundTickAt = now
      for _, side in ipairs({ coalition.side.BLUE, coalition.side.RED }) do
        for _, g in ipairs(coalition.getGroups(side, Group.Category.AIRPLANE) or {}) do
          local gid = g:getID()
          for _, u in ipairs(g:getUnits() or {}) do
            if u and u:isExist() and u:getPlayerName() and u:inAir() and isWarbirdType(u:getTypeName()) then
              local p = u:getPoint()
              local uName = u:getName()
              unitFarFrom[uName] = unitFarFrom[uName] or {}
              local farTbl = unitFarFrom[uName]
              for _, af in ipairs(airfields) do
                local dx = p.x - af.x
                local dz = p.z - af.z
                local dSq = dx * dx + dz * dz
                -- Mark airfield as "departed/distant" once player is > 12 NM (22,224 m) away
                if dSq > FAR_DIST_SQ then
                  farTbl[af.key] = true
                elseif farTbl[af.key] and dSq <= IN_MAX_SQ and dSq >= IN_MIN_SQ then
                  -- Player is closing into the 8-10 NM inbound window
                  local nKey = uName .. ":" .. af.key
                  if not inboundNotified[nKey] or (now - inboundNotified[nKey]) > 900 then
                    inboundNotified[nKey] = now
                    local nm = math.floor((math.sqrt(dSq) / 1852) + 0.5)
                    trigger.action.outTextForGroup(
                      gid,
                      string.format("[%d NM to %s — Call Tower inbound for pattern entry]", nm, af.name),
                      6,
                      false
                    )
                  end
                end
              end
            end
          end
        end
      end
    end)
  end

  -- --------------------------------------------------------------------------
  -- 7. Battle-Damage Watcher (Reserved — Smoke/Flares Strictly Driven by Mayday)
  -- --------------------------------------------------------------------------
  -- Intentionally does NOT pop unrequested smoke/flares at random overflown airfields
  -- when taking flak/gunfire; only the pilot's actual Mayday call lights up the single
  -- locked emergency airfield!
  local function setupDamageWatcher() end
  local function tickDamagedHoming() end

  -- --------------------------------------------------------------------------
  -- 8. 1944 SCR-522 Crystal-Sync (Auto-Reads Cockpit Ch A / B / C / D)
  -- --------------------------------------------------------------------------
  -- Reads the player's cockpit SCR-522 preset channels from env.mission,
  -- detects the Home (Takeoff) airfield and Mission Landing Waypoint (Dest),
  -- and exports them to %TMP%\DcsAtc-WarbirdsCrystals.txt so DCS-ATC Warbirds
  -- automatically syncs Ch A = Takeoff, Ch B = Landing, Ch C = Fighter Control.
  local DEFAULT_CRYSTALS = {
    ["P-51D"]            = { 105.0, 124.0, 131.0, 139.0 },
    ["P-51D-30-NA"]      = { 105.0, 124.0, 131.0, 139.0 },
    ["TF-51D"]           = { 105.0, 124.0, 131.0, 139.0 },
    ["P-47D-30"]         = { 105.0, 124.0, 125.0, 126.0 },
    ["P-47D-30bl1"]      = { 105.0, 124.0, 125.0, 126.0 },
    ["P-47D-40"]         = { 105.0, 124.0, 125.0, 126.0 },
    ["SpitfireLFMkIX"]   = { 105.0, 124.0, 121.0, 131.0 },
    ["SpitfireLFMkIXCW"] = { 105.0, 124.0, 121.0, 131.0 },
    ["MosquitoFBMkVI"]   = { 105.0, 124.0, 122.0, 125.0 },
    ["F4U-1D"]           = { 105.0, 124.0, 122.0, 125.0 },
    ["F4U-1D_CW"]        = { 105.0, 124.0, 122.0, 125.0 },
  }

  local function normMhz(v)
    local n = tonumber(v)
    if not n or n <= 0 then return nil end
    if n > 1000000 then n = n / 1000000.0
    elseif n > 1000 then n = n / 1000.0 end
    if n < 20 or n > 500 then return nil end
    return math.floor(n * 1000 + 0.5) / 1000
  end

  local function findMissionUnitAndGroup(unitName)
    if not env or not env.mission or not env.mission.coalition then return nil, nil end
    for _, sideKey in ipairs({ "blue", "red", "neutrals" }) do
      local c = env.mission.coalition[sideKey]
      if c and c.country then
        for _, country in ipairs(c.country) do
          if country.plane and country.plane.group then
            for _, grp in ipairs(country.plane.group) do
              if grp.units then
                for _, u in ipairs(grp.units) do
                  if u.name == unitName then
                    return u, grp
                  end
                end
              end
            end
          end
        end
      end
    end
    return nil, nil
  end

  local function findNearestAirfieldName(px, pz, maxDistM)
    local bestName, bestD = "", maxDistM or 15000
    for _, af in ipairs(airfields) do
      local d = math.sqrt((px - af.x)^2 + (pz - af.z)^2)
      if d < bestD then
        bestName, bestD = af.name, d
      end
    end
    return bestName
  end

  local function findAirbaseNameById(abId)
    if not abId then return "" end
    local ok, list = pcall(world.getAirbases)
    if ok and list then
      for _, ab in ipairs(list) do
        local okId, id = pcall(function() return ab:getID() end)
        if okId and id == abId then
          local okN, nm = pcall(function() return ab:getName() end)
          if okN and nm then return nm end
        end
      end
    end
    return ""
  end

  local lastCrystalKey = ""
  local lastCrystalCheckAt = -100
  local lastWingFreqMhz = nil

  local function syncWingmenRadioFreq(freqMhz)
    pcall(function()
      if not isWwiiActive() or not freqMhz or freqMhz < 100 or freqMhz > 400 then return end
      if lastWingFreqMhz and math.abs(lastWingFreqMhz - freqMhz) < 0.005 then return end
      for _, side in ipairs({ coalition.side.BLUE, coalition.side.RED }) do
        for _, g in ipairs(coalition.getGroups(side, Group.Category.AIRPLANE) or {}) do
          if g and g:isExist() then
            local hasPlayer = false
            local unitCount = 0
            for _, u in ipairs(g:getUnits() or {}) do
              if u and u:isExist() then
                unitCount = unitCount + 1
                if u:getPlayerName() and isWarbirdType(u:getTypeName()) then
                  hasPlayer = true
                end
              end
            end
            if hasPlayer and unitCount > 1 then
              local ctrl = g:getController()
              if ctrl then
                local modAm = (radio and radio.modulation and radio.modulation.AM) or 0
                ctrl:setCommand({
                  id = "SetFrequency",
                  params = { frequency = freqMhz * 1000000, modulation = modAm }
                })
                lastWingFreqMhz = freqMhz
                env.info(string.format("[DCS-ATC-WARBIRDS] Synced flight AI wingmen radio -> %.2f MHz", freqMhz))
              end
              return
            end
          end
        end
      end
    end)
  end

  local function pollWingFreqSync()
    pcall(function()
      if not isWwiiActive() or not io or not lfs or not lfs.tempdir then return end
      local wfPath = lfs.tempdir() .. "DcsAtc-WarbirdsWingFreq.txt"
      local f = io.open(wfPath, "r")
      if not f then return end
      local raw = f:read("*a")
      f:close()
      pcall(os.remove, wfPath)
      local mhz = tonumber(raw and raw:match("^%s*([%d%.]+)"))
      if mhz then syncWingmenRadioFreq(mhz) end
    end)
  end

  local function syncPlayerCrystals()
    pcall(function()
      if not isWwiiActive() then return end
      if not io or not lfs or not lfs.tempdir then return end
      local now = timer.getTime()
      -- Once crystals are synced for the current slot, only re-check every 5s (keeps DCS main thread zero-overhead)
      if lastCrystalKey ~= "" and (now - lastCrystalCheckAt) < 5.0 then return end
      lastCrystalCheckAt = now

      local playerUnit = nil
      for _, side in ipairs({ coalition.side.BLUE, coalition.side.RED }) do
        for _, g in ipairs(coalition.getGroups(side, Group.Category.AIRPLANE) or {}) do
          for _, u in ipairs(g:getUnits() or {}) do
            if u and u:isExist() and u:getPlayerName() and isWarbirdType(u:getTypeName()) then
              playerUnit = u
              break
            end
          end
          if playerUnit then break end
        end
        if playerUnit then break end
      end
      if not playerUnit then return end

      local uName = playerUnit:getName() or ""
      wcPlayerUnitName = uName
      local uType = playerUnit:getTypeName() or ""
      local uId   = tostring(playerUnit:getID() or 0)
      local key   = uName .. "|" .. uType .. "|" .. uId
      if key == lastCrystalKey then return end
      lastCrystalKey = key

      -- Plane switch / respawn (e.g. RAlt+J into a wingman): clear any prior Mayday pyro lock
      activeMaydayAfKey = nil
      activeMaydayAt = -1000
      smokeDroppedAt = {}
      emergencyActive = {}
      lastWingFreqMhz = nil

      local mUnit, mGrp = findMissionUnitAndGroup(uName)
      local ch = { nil, nil, nil, nil }

      -- Read exact SCR-522 / VHF crystal channels from env.mission
      if mUnit and mUnit.Radio then
        for _, r in pairs(mUnit.Radio) do
          if type(r) == "table" and type(r.channels) == "table" then
            for i = 1, 4 do
              local f = normMhz(r.channels[i] or r.channels[tostring(i)])
              if f and not ch[i] then ch[i] = f end
            end
            if ch[1] and ch[2] and ch[3] then break end
          end
        end
      end

      -- Fallback to known DCS default SCR-522 crystals if mission omitted Radio table
      local def = DEFAULT_CRYSTALS[uType] or { 105.0, 124.0, 131.0, 139.0 }
      for i = 1, 4 do
        if not ch[i] then ch[i] = def[i] end
      end

      -- Detect HOME (Takeoff) airfield from spawn position, flight plan takeoff WP, or Warclock home
      local pt = playerUnit:getPoint()
      local homeName = pt and findNearestAirfieldName(pt.x, pt.z, 12000) or ""
      if homeName == "" and mGrp and mGrp.route and mGrp.route.points and mGrp.route.points[1] then
        local wp1 = mGrp.route.points[1]
        if wp1.airdromeId then
          homeName = findAirbaseNameById(wp1.airdromeId)
        end
      end
      if homeName == "" and type(DCSCAMP_ATC) == "table" and type(DCSCAMP_ATC.home) == "string" and DCSCAMP_ATC.home ~= "" then
        homeName = DCSCAMP_ATC.home:gsub("^[AB]%-?%d+%s+", "")
      end

      -- Detect DEST (Landing) airfield from mission flight plan Land waypoint (fallback to Warclock alternate field)
      local destName = ""
      if mGrp and mGrp.route and mGrp.route.points then
        local pts = mGrp.route.points
        for i = #pts, 1, -1 do
          local wp = pts[i]
          if wp and (wp.type == "Land" or wp.action == "Landing") then
            if wp.airdromeId then
              destName = findAirbaseNameById(wp.airdromeId)
            end
            if destName == "" and wp.x and wp.y then
              destName = findNearestAirfieldName(wp.x, wp.y, 10000)
            end
            break
          end
        end
      end
      if (destName == "" or destName == homeName) and type(DCSCAMP_ATC) == "table" and type(DCSCAMP_ATC.alt) == "string" and DCSCAMP_ATC.alt ~= "" then
        local cleanAlt = DCSCAMP_ATC.alt:gsub("^[AB]%-?%d+%s+", "")
        if cleanAlt ~= "" and cleanAlt ~= homeName then
          destName = cleanAlt
        end
      end

      local sideNum = playerUnit:getCoalition() or 2
      local outPath = lfs.tempdir() .. "DcsAtc-WarbirdsCrystals.txt"
      local f = io.open(outPath, "w")
      if f then
        f:write(string.format(
          "UNIT=%s\nTYPE=%s\nSIDE=%d\nHOME=%s\nDEST=%s\nA=%.3f\nB=%.3f\nC=%.3f\nD=%.3f\n",
          uName, uType, sideNum, homeName, destName, ch[1], ch[2], ch[3], ch[4]
        ))
        f:close()
      end

      local destLabel = (destName ~= "" and destName ~= homeName) and destName or "Select Airfield"
      local homeLabel = (homeName ~= "") and homeName or "Nearest Field"
      local msg = string.format(
        "[SCR-522 CRYSTALS]  Ch A: %s (%.2f)  |  Ch B: %s (%.2f)  |  Ch C: Fighter Control (%.2f)  |  Ch D: Flight (%.2f)",
        homeLabel, ch[1], destLabel, ch[2], ch[3], ch[4]
      )
      trigger.action.outTextForGroup(playerUnit:getGroup():getID(), msg, 10)
      env.info("[DCS-ATC-WARBIRDS] " .. msg)
    end)
  end

  -- --------------------------------------------------------------------------
  -- 9. On-Screen Banner Relay (from DcsAtcWarbirds.dll: Crystal Card & Mayday)
  -- --------------------------------------------------------------------------
  local function pollWarbirdsBanner()
    pcall(function()
      if not isWwiiActive() or not io or not lfs or not lfs.tempdir then return end
      local bPath = lfs.tempdir() .. "DcsAtc-WarbirdsBanner.txt"
      local f = io.open(bPath, "r")
      if not f then return end
      local msg = f:read("*a")
      f:close()
      pcall(os.remove, bPath)
      if not msg or msg == "" then return end
      msg = msg:gsub("^%s+", ""):gsub("%s+$", "")
      if msg == "" then return end

      local dur = msg:find("%[MAYDAY%]") and 12 or 10

      -- Silent green flare trigger for 1944 Warbirds simplified landing clearance
      -- Supports optional speech-synced delay tag: "[FLARE_GREEN:8.5] Azeville"
      if msg:find("^%[FLARE_GREEN") then
        local customDelay = tonumber(msg:match("^%[FLARE_GREEN:([%d%.]+)%]")) or 7.0
        local af = findAirfieldByTextOrPlayer(msg)
        if af then
          local isEmg = emergencyActive[af.key] and (timer.getTime() - emergencyActive[af.key] < 600)
          fireVeryFlareSalvo(af, FLARE.GREEN, isEmg and 3 or 2, isEmg and SMOKE.GREEN or nil, customDelay, 1.5)
        end
        return
      end

      -- On-demand airfield homing flare (even when not inbound — helps spot the strip from far out)
      if msg:find("^%[FLARE_HOMING%]") then
        local af = findAirfieldByTextOrPlayer(msg)
        if af then
          fireVeryFlareSalvo(af, FLARE.YELLOW, 2, nil, 1.0, 1.5)
        end
        return
      end

      -- On-demand target-area marker flare: "[FLARE_POS:x|z|color]"
      if msg:find("^%[FLARE_POS:") then
        local xs, zs, cs = msg:match("^%[FLARE_POS:([%-0-9%.]+)%|([%-0-9%.]+)%|?(%d*)%]")
        local tx, tz = tonumber(xs), tonumber(zs)
        local col = tonumber(cs) or FLARE.YELLOW
        if tx and tz then
          -- Snap to nearest live hostile ground/ship unit within 1500m if one is moving nearby
          local bestD2 = 1500 * 1500
          local sx, sz = tx, tz
          local mySide = (type(DCSCAMP_ATC) == "table" and tonumber(DCSCAMP_ATC.side)) or 2
          local enemySide = 3 - mySide
          for _, gCat in ipairs({ Group.Category.GROUND, Group.Category.SHIP }) do
            for _, g in ipairs(coalition.getGroups(enemySide, gCat) or {}) do
              if g and g:isExist() then
                for _, u in ipairs(g:getUnits() or {}) do
                  if u and u:isExist() and (u:getLife() or 0) > 1.0 then
                    local pt = u:getPoint()
                    if pt then
                      local dx, dz = pt.x - tx, pt.z - tz
                      local d2 = dx * dx + dz * dz
                      if d2 < bestD2 then
                        bestD2 = d2
                        sx, sz = pt.x, pt.z
                      end
                    end
                    break
                  end
                end
              end
            end
          end

          local now = timer.getTime()
          local baseY = land.getHeight({ x = sx, y = sz })
          for i = 0, 1 do
            local shotPt = { x = sx + (i * 12), y = baseY + 10, z = sz + (i * 8) }
            local az = (45 + i * 90) % 360
            local delay = 0.5 + (i * 1.5)
            timer.scheduleFunction(function()
              pcall(trigger.action.signalFlare, shotPt, col, az)
            end, nil, now + delay)
          end
        end
        return
      end

      -- If this is a Warbirds Mayday redirect banner, light up ONLY the single locked emergency airfield
      -- with 3 Red Very Flares + Orange Smoke (smoke popped once per emergency!)
      if msg:find("%[MAYDAY%]") then
        local af = findAirfieldByTextOrPlayer(msg)
        if af then
          triggerSingleMaydayPyro(af)
        end
      end

      -- Delay banner display by 0.55s so closing the VR radial wheel (clearView=true) never wipes it!
      timer.scheduleFunction(function()
        pcall(function()
          local shown = false
          for _, side in ipairs({ coalition.side.BLUE, coalition.side.RED }) do
            for _, g in ipairs(coalition.getGroups(side, Group.Category.AIRPLANE) or {}) do
              for _, u in ipairs(g:getUnits() or {}) do
                if u and u:isExist() and u:getPlayerName() then
                  trigger.action.outTextForGroup(g:getID(), msg, dur, false)
                  shown = true
                  break
                end
              end
            end
          end
          if not shown then
            trigger.action.outText(msg, dur, false)
          end
        end)
      end, nil, timer.getTime() + 0.55)
    end)
  end

  -- --------------------------------------------------------------------------
  -- 10. 1944 On-Demand Fighter Control Ground / Naval Recon Intel Snapshot
  -- --------------------------------------------------------------------------
  -- Runs strictly inside the mission scripting host (SP / self-hosted coop).
  -- Never modifies DCS install files and is never executed on MP clients
  -- (100% Multiplayer Integrity Check safe).
  local lastGroundSyncAt = -100
  local lastGroundWriteAt = -100
  local lastGroundPayload = ""
  local typeCatCache = {}

  local function classifyGroundUnit(u)
    local ok, cat = pcall(function()
      local tn = tostring(u:getTypeName() or "")
      if tn ~= "" and typeCatCache[tn] then return typeCatCache[tn] end
      local d = u:getDesc()
      local attr = d and d.attributes or {}
      local res = "ground"
      if attr["Tanks"] or attr["HeavyArmoredUnits"] then res = "tanks"
      elseif attr["Air Defence"] or attr["AAA"] or attr["SAM related"] or attr["Mobile AAA"] then res = "flak"
      elseif attr["Artillery"] or attr["MLRS"] then res = "artillery"
      elseif attr["IFV"] or attr["APC"] or attr["Armored vehicles"] then res = "armor"
      elseif attr["Trains"] then res = "trains"
      elseif attr["Trucks"] or attr["Unarmed vehicles"] then res = "convoy"
      elseif attr["Infantry"] then res = "infantry"
      elseif attr["Ships"] or attr["Armed ships"] or attr["Unarmed ships"] then res = "ships"
      else
        local low = tn:lower()
        if low:find("tank") or low:find("panzer") or low:find("tiger") or low:find("panther") or low:find("sherman") or low:find("cromwell") or low:find("churchill") or low:find("stug") or low:find("jagd") then res = "tanks"
        elseif low:find("flak") or low:find("bofors") or low:find("aaa") then res = "flak"
        elseif low:find("truck") or low:find("opel") or low:find("bedford") or low:find("kubel") or low:find("willys") or low:find("cckw") then res = "convoy"
        elseif low:find("halftrack") or low:find("sdkfz") or low:find("armored") or low:find("puma") or low:find("m8") then res = "armor"
        elseif low:find("train") or low:find("locomotive") then res = "trains" end
      end
      if tn ~= "" then typeCatCache[tn] = res end
      return res
    end)
    return (ok and cat) or "ground"
  end

  local CAT_PRIO = {
    tanks = 7, armor = 6, flak = 5, artillery = 4, ships = 4, trains = 4, convoy = 3, infantry = 2, ground = 1
  }

  local function syncGroundIntel()
    pcall(function()
      if not isWwiiActive() or not io or not lfs or not lfs.tempdir then return end
      local now = timer.getTime()
      -- Scan every 60s (ground columns move slowly; eliminates main-thread frame dips on dense Normandy missions!)
      if lastGroundSyncAt > -50 and (now - lastGroundSyncAt) < 60.0 then return end
      lastGroundSyncAt = now

      local lines = {}
      for side = 1, 2 do
        local enemySide = 3 - side
        for _, gCat in ipairs({ Group.Category.GROUND, Group.Category.SHIP }) do
          for _, g in ipairs(coalition.getGroups(enemySide, gCat) or {}) do
            if g and g:isExist() then
              local sumX, sumZ, cnt, moving = 0, 0, 0, 0
              local bestCat, bestPrio = (gCat == Group.Category.SHIP) and "ships" or "ground", 0
              for _, u in ipairs(g:getUnits() or {}) do
                if u and u:isExist() and (u:getLife() or 0) > 1.0 then
                  local pt = u:getPoint()
                  if pt then
                    sumX = sumX + pt.x
                    sumZ = sumZ + pt.z
                    cnt = cnt + 1
                    local vel = u:getVelocity()
                    if vel then
                      local spd = math.sqrt((vel.x or 0)^2 + (vel.z or 0)^2)
                      if spd > 0.8 then moving = 1 end
                    end
                    local c = (gCat == Group.Category.SHIP) and "ships" or classifyGroundUnit(u)
                    local pr = CAT_PRIO[c] or 1
                    if pr > bestPrio then bestCat, bestPrio = c, pr end
                  end
                end
              end
              if cnt > 0 then
                lines[#lines + 1] = string.format("%d|%s|%d|%d|%.1f|%.1f", side, bestCat, cnt, moving, sumX / cnt, sumZ / cnt)
              end
            end
          end
        end
      end

      local payload = table.concat(lines, "\n")
      if payload ~= lastGroundPayload then
        lastGroundPayload = payload
        lastGroundWriteAt = now
        local outPath = lfs.tempdir() .. "DcsAtc-WarbirdsGround.txt"
        local f = io.open(outPath, "w")
        if f then
          f:write(payload)
          f:close()
        end
      end
    end)
  end

  -- --------------------------------------------------------------------------
  -- 11. Warclock 1944 Dynamic Campaign Context Bridge (Optional / Zero-Config)
  -- --------------------------------------------------------------------------
  local lastWarclockSyncAt = -100
  local lastWarclockPayload = ""
  local cleanedStaleWarclock = false

  local function wcClean(s)
    return tostring(s or ""):gsub("[\r\n]", " "):gsub("|", "/")
  end

  local function syncWarclockContext()
    pcall(function()
      if not io or not lfs or not lfs.tempdir then return end
      local outPath = lfs.tempdir() .. "DcsAtc-Warclock.txt"
      if type(DCSCAMP_ATC) ~= "table" then
        if not cleanedStaleWarclock then
          cleanedStaleWarclock = true
          pcall(os.remove, outPath)
        end
        return
      end

      local now = timer.getTime()
      if lastWarclockSyncAt > -50 and (now - lastWarclockSyncAt) < 15.0 then return end
      lastWarclockSyncAt = now

      local alive, total = 0, 0
      for _, r in ipairs(DCSCAMP_ATC.radars or {}) do
        total = total + 1
        local rid = r.id
        local isAlive = r.alive == true
        if isAlive and rid then
          if wcDeadRadars[rid] then
            isAlive = false
          else
            local gname = "O" .. tostring(rid) .. " " .. tostring(r.name or "")
            local g = Group.getByName(gname)
            if g then
              if not g:isExist() or (g:getSize() or 0) <= 0 then
                wcDeadRadars[rid] = true
                isAlive = false
              end
            end
          end
        end
        if isAlive then alive = alive + 1 end
      end
      wcRadarsAlive = alive
      wcRadarsTotal = (total > 0) and total or (tonumber(DCSCAMP_ATC.radarsTotal) or 0)
      if total == 0 and DCSCAMP_ATC.radarsAlive ~= nil then
        wcRadarsAlive = tonumber(DCSCAMP_ATC.radarsAlive) or 0
      end

      local cName, cX, cZ, cHdg, cFreq = "", 0, 0, 0, 127.5
      if type(DCSCAMP_ATC.carrier) == "table" then
        local c = DCSCAMP_ATC.carrier
        cName = tostring(c.name or "")
        cX = tonumber(c.x) or 0
        cZ = tonumber(c.z) or 0
        cHdg = tonumber(c.hdg) or 0
        cFreq = tonumber(c.freq) or 127.5
        if cName ~= "" then
          local u = Unit.getByName(cName)
          if u and u:isExist() then
            local p = u:getPoint()
            if p then cX, cZ = p.x, p.z end
            local pos = u:getPosition()
            if pos and pos.x then
              cHdg = math.floor((math.deg(math.atan2(pos.x.z, pos.x.x)) + 360) % 360 + 0.5)
            end
          end
        end
      end

      local tName, tX, tZ, tFlak = "", 0, 0, ""
      if type(DCSCAMP_ATC.target) == "table" then
        tName = tostring(DCSCAMP_ATC.target.name or "")
        tX = tonumber(DCSCAMP_ATC.target.x) or 0
        tZ = tonumber(DCSCAMP_ATC.target.z) or 0
        tFlak = tostring(DCSCAMP_ATC.target.flakText or "")
      end

      local closedList, sideList = {}, {}
      for _, af in ipairs(DCSCAMP_ATC.airfields or {}) do
        local n = wcClean(af.name)
        if n ~= "" then
          if af.closed then closedList[#closedList + 1] = n end
          if af.side then sideList[#sideList + 1] = n .. "=" .. tostring(af.side) end
        end
      end

      local wcPayload = table.concat({
        "ACTIVE=1",
        "CAMPAIGN=" .. wcClean(DCSCAMP_ATC.campaign),
        "THEATER=" .. wcClean(DCSCAMP_ATC.theater),
        "SIDE=" .. tostring(tonumber(DCSCAMP_ATC.side) or 2),
        "CALLSIGN=" .. wcClean(DCSCAMP_ATC.callsign),
        "TASK=" .. wcClean(DCSCAMP_ATC.task),
        "TOT=" .. wcClean(DCSCAMP_ATC.tot),
        "HOME=" .. wcClean(DCSCAMP_ATC.home),
        "HOME_CARRIER=" .. (DCSCAMP_ATC.homeCarrier and "1" or "0"),
        "ALT=" .. wcClean(DCSCAMP_ATC.alt),
        "TARGET_NAME=" .. wcClean(tName),
        "TARGET_X=" .. string.format("%.1f", tX),
        "TARGET_Z=" .. string.format("%.1f", tZ),
        "FLAK=" .. wcClean(tFlak),
        "RADARS_ALIVE=" .. tostring(wcRadarsAlive or 0),
        "RADARS_TOTAL=" .. tostring(wcRadarsTotal or 0),
        "CARRIER_NAME=" .. wcClean(cName),
        "CARRIER_X=" .. string.format("%.1f", cX),
        "CARRIER_Z=" .. string.format("%.1f", cZ),
        "CARRIER_HDG=" .. string.format("%.0f", cHdg),
        "CARRIER_FREQ=" .. string.format("%.2f", cFreq),
        "NIGHT_LIGHTS=" .. (DCSCAMP_ATC.nightLights and "1" or "0"),
        "CLOSED_AF=" .. table.concat(closedList, "|"),
        "SIDE_AF=" .. table.concat(sideList, ";"),
      }, "\n") .. "\n"

      if wcPayload ~= lastWarclockPayload then
        lastWarclockPayload = wcPayload
        local f = io.open(outPath, "w")
        if f then
          f:write(wcPayload)
          f:close()
        end
      end
    end)
  end

  -- --------------------------------------------------------------------------
  -- 12. On-Demand Ground Recon Target Smoke (Shared with Voice/Wheel Request)
  -- --------------------------------------------------------------------------
  local function pollTargetSmoke()
    pcall(function()
      if not isWwiiActive() or not io or not lfs or not lfs.tempdir then return end
      local sPath = lfs.tempdir() .. "DcsAtc-WarbirdsSmoke.txt"
      local f = io.open(sPath, "r")
      if not f then return end
      local raw = f:read("*a")
      f:close()
      pcall(os.remove, sPath)
      if not raw or raw == "" then return end

      local xs, zs, cs = raw:match("^%s*([%-0-9%.]+)%|([%-0-9%.]+)%|?(%d*)")
      local tx, tz = tonumber(xs), tonumber(zs)
      local col = tonumber(cs) or 3
      if not tx or not tz then return end

      -- Snap to nearest live hostile ground/ship unit within 1500m if one is moving nearby
      local bestD2 = 1500 * 1500
      local sx, sz = tx, tz
      local mySide = (type(DCSCAMP_ATC) == "table" and tonumber(DCSCAMP_ATC.side)) or 2
      local enemySide = 3 - mySide
      for _, gCat in ipairs({ Group.Category.GROUND, Group.Category.SHIP }) do
        for _, g in ipairs(coalition.getGroups(enemySide, gCat) or {}) do
          if g and g:isExist() then
            for _, u in ipairs(g:getUnits() or {}) do
              if u and u:isExist() and (u:getLife() or 0) > 1.0 then
                local pt = u:getPoint()
                if pt then
                  local dx, dz = pt.x - tx, pt.z - tz
                  local d2 = dx * dx + dz * dz
                  if d2 < bestD2 then
                    bestD2 = d2
                    sx, sz = pt.x, pt.z
                  end
                end
                break
              end
            end
          end
        end
      end

      local px = sx + 15
      pcall(trigger.action.smoke, { x = px, y = land.getHeight({ x = px, y = sz }), z = sz }, col)
    end)
  end

  -- --------------------------------------------------------------------------
  -- Startup
  -- --------------------------------------------------------------------------
  timer.scheduleFunction(function()
    pcall(function()
      loadAirfields()
      hookOutText()
      setupDamageWatcher()
      syncWarclockContext()
      syncPlayerCrystals()
      syncGroundIntel()
      timer.scheduleFunction(function(_, t)
        pollWarbirdsBanner()
        pollWingFreqSync()
        pollTargetSmoke()
        pollAtcLog()
        tickInboundCue()
        tickDamagedHoming()
        syncWarclockContext()
        syncPlayerCrystals()
        syncGroundIntel()
        return t + 1.0
      end, nil, timer.getTime() + 1.0)
      env.info(string.format("[DCS-ATC-WARBIRDS] USAAF 1944 active=%s (%d airfields)", tostring(isWwiiActive()), #airfields))
    end)
  end, nil, timer.getTime() + 0.5)
end
