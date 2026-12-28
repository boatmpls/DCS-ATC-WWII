// ============================================================================
// DcsAtcWarbirds.cs — .NET 8 StartupHook for DCS-ATC (1944 USAAF Warbirds Mode)
// ============================================================================
// Loaded automatically by .NET 8 StartupHookProvider before DcsAtc.Program.Main.
// Dynamically switches the radial wheel (PNG & VR text), incoming voice dictionary,
// altimeter units (inHg), speed units (statute MPH), and outgoing Pilot/Controller
// speech & text to 1944 USAAF WWII terminology when on WWII maps (Normandy,
// TheChannel, MarianasWWII) or flying a WWII warbird.
// Leaves modern jet missions 100% stock.
// ============================================================================

using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

internal class StartupHook
{
    public static void Initialize()
    {
        try
        {
            DcsAtc.WarbirdsRuntime.Install();
        }
        catch (Exception ex)
        {
            try
            {
                string log = Path.Combine(AppContext.BaseDirectory, "atc-log.txt");
                File.AppendAllText(log, $"[Warbirds] StartupHook error: {ex.Message}\r\n");
            }
            catch { }
        }
    }
}

namespace DcsAtc
{
    public static class WarbirdsRuntime
    {
        private static readonly HashSet<string> WwiiTheatres = new(StringComparer.OrdinalIgnoreCase)
        {
            "Normandy", "TheChannel", "MarianasWWII", "MarianaIslandsWWII"
        };

        private static readonly Regex WarbirdAcRegex = new(
            @"^(P-51|TF-51|P-47|F4U|Bf-109|FW-190|Spitfire|I-16|Mosquito|C-47|A-20|B-17|Ju-88)",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        // Top-level wheel category translation (1944 USAAF Display Label -> Internal Role Key)
        private static readonly Dictionary<string, string> TopLabelToRole = new(StringComparer.OrdinalIgnoreCase)
        {
            ["Ground"]            = "Ground",
            ["Tower"]             = "Tower",
            ["Control"]           = "Approach",
            ["Fighter Control"]   = "AWACS",
            ["Mayday / Emergency"] = "Emergency",
            ["Air-Sea Rescue"]    = "CSAR",
            ["General"]           = "General"
        };

        private static readonly Dictionary<string, string> RoleToTopLabel = new(StringComparer.OrdinalIgnoreCase)
        {
            ["Ground"]    = "Ground",
            ["Tower"]     = "Tower",
            ["Approach"]  = "Control",
            ["AWACS"]     = "Fighter Control",
            ["Emergency"] = "Mayday / Emergency"
        };

        // Wheel slice label mapping (Stock Label -> 1944 USAAF Label, zero RAF terminology)
        private static readonly Dictionary<string, string> WheelLabelMap = new(StringComparer.Ordinal)
        {
            // Top-level categories
            ["Ground"]                       = "Ground",
            ["Tower"]                        = "Tower",
            ["Approach"]                     = "Control",
            ["AWACS"]                        = "Fighter Control",
            ["Emergency"]                    = "Mayday / Emergency",
            ["Notfall"]                      = "Mayday / Emergency",

            // Ground
            ["Request startup"]              = "Request Engine Start",
            ["Request taxi"]                 = "Request Taxi",
            ["Vacated, taxi to parking"]     = "Clear of Runway, Taxi to Parking",
            ["Progressive taxi"]             = "Request Taxi Instructions",
            ["Say again taxi"]               = "Say Again Taxi",
            ["Hot brakes"]                   = "Hot Brakes",

            // Tower
            ["Ready for departure"]          = "Ready for Takeoff",
            ["Ready, closed pattern"]        = "Ready — Closed Pattern",
            ["Initial"]                      = "Initial (Overhead Break)",
            ["Overhead"]                     = "Overhead Break",
            ["Base, gear down"]              = "Base — Gear Down & Locked",
            ["Final, gear down, full stop"]  = "Final — Gear Down & Locked",
            ["Base, touch and go"]           = "Base — Touch and Go",
            ["Going around"]                 = "Going Around",
            ["Closed / SFO"]                 = "Pattern / Dead-Stick",
            ["Request closed"]               = "Request Closed Pattern",
            ["Request departure"]            = "Clear of Pattern",
            ["Request SFO"]                  = "Practice Dead-Stick",
            ["High key"]                     = "High Key",
            ["Low key, gear down"]           = "Low Key — Gear Down & Locked",
            ["Ready, unrestricted climb"]    = "Ready — Max Climb",
            ["Ready, tactical departure"]    = "Ready — Tactical Takeoff",

            // Control (formerly Approach)
            ["Airborne (after takeoff)"]     = "Airborne — Climbing Out",
            ["Airborne (nach Start)"]        = "Airborne — Climbing Out",
            ["Inbound for landing"]          = "Inbound — Request Pattern Entry",
            ["Inbound, pattern work"]        = "Inbound — Pattern Work",
            ["Request ILS / straight in"]    = "Request Straight-In Visual",
            ["Cancel approach"]              = "Break Off Approach",
            ["Abmelden (cancel approach)"]   = "Break Off Approach",
            ["Traffic"]                      = "Nearby Aircraft",
            ["Verkehr"]                      = "Nearby Aircraft",
            ["Traffic in sight"]             = "Aircraft in Sight",
            ["Negative contact"]             = "No Visual on Aircraft",
            ["C R P"]                        = "Position Report",
            ["Report airspeed"]              = "Report Airspeed (MPH)",
            ["Fahrt melden"]                 = "Report Airspeed (MPH)",
            ["Request higher"]               = "Request Higher Altitude",
            ["Leaving the zone"]             = "Clear of Pattern",

            // Fighter Control (formerly AWACS)
            ["Check in"]                     = "Check In",
            ["Picture"]                      = "Request Tactical Picture",
            ["Bogey dope"]                   = "Request Bandit Dope",
            ["Sort"]                         = "Request Target Sort",
            ["Vector nearest airfield"]      = "Heading to Nearest Field",
            ["Vektor nächster Platz"]        = "Heading to Nearest Field",
            ["Check out"]                    = "Leaving Frequency",
            ["Combat"]                       = "Tactical / Combat",
            ["Gefecht"]                      = "Tactical / Combat",
            ["Committing"]                   = "Engaging Bandit",
            ["Splash"]                       = "Bandit Destroyed",
            ["Request support"]              = "Request Support",
            ["Unable"]                       = "Unable",
            ["Winchester"]                   = "Out of Ammo — Returning",
            ["Bingo, RTB"]                   = "Low Fuel — Returning to Base",

            // Mayday / Emergency
            ["Triebwerksausfall"]            = "Engine Failure",
            ["Treibstoff"]                   = "Fuel Emergency",
            ["Hydraulik"]                    = "Hydraulic Failure",
            ["Gefechtsschaden"]              = "Battle Damage",
            ["Medizinisch"]                  = "Medical Emergency",
            ["Vogelschlag"]                  = "Bird Strike",
            ["Minimum fuel"]                 = "Low Fuel",
            ["Spritmangel"]                  = "Low Fuel",
            ["Hung ordnance"]                = "Hung Bombs / Rockets",
            ["Flameout, high key"]           = "Engine Out — High Key",
            ["Cancel emergency"]             = "Cancel Emergency",
            ["Notfall beenden"]              = "Cancel Emergency",

            // CSAR / General
            ["CSAR pickup"]                  = "Air-Sea Rescue Pickup",
            ["CSAR übernehmen"]              = "Air-Sea Rescue Pickup",
            ["CSAR smoke / flare"]           = "Request Rescue Flare",
            ["CSAR Rauch/Leuchtkugel"]       = "Request Rescue Flare",
            ["Allgemein"]                    = "General",
            ["Platz wählen"]                 = "Select Airfield",
            ["QNH / weather"]                = "Altimeter & Weather",
            ["ATIS hören"]                   = "Listen to Weather",
            ["Request zone transit"]         = "Request Airspace Transit",
            ["Prüfflug an/aus"]              = "Checkride On/Off",
            ["Einstellungen"]                = "Settings"
        };

        // Modern-only or unnecessary situational commands hidden from the wheel when in WWII mode
        private static readonly HashSet<string> HiddenInWwii = new(StringComparer.OrdinalIgnoreCase)
        {
            "Ground: request IFR clearance",
            "Ground: request progressive taxi",
            "Ground: say again taxi route",
            "Ground: hot brakes",
            "Approach: airborne, climbing",
            "Approach: inbound for landing",
            "Approach: inbound for pattern work, touch and go",
            "Approach: request straight in",
            "Approach: request flight following",
            "Approach: cancel approach",
            "Approach: C R P",
            "Approach: report airspeed",
            "Approach: say again",
            "Approach: request higher",
            "Approach: leaving the control zone",
            "Approach: request zone transit",
            "Approach: hung ordnance",
            "Tower: ready for departure, closed pattern",
            "Tower: ready for departure, practice approach",
            "Tower: ready for departure, request unrestricted climb",
            "Tower: ready for departure, request tactical departure",
            "Tower: initial",
            "Tower: overhead",
            "Tower: base, gear down",
            "Tower: base, gear down, full stop",
            "Tower: final, gear down, full stop",
            "Tower: base, gear down, touch and go",
            "Tower: base, touch and go",
            "Tower: request closed traffic",
            "Tower: request departure",
            "Tower: request S F O",
            "Tower: high key",
            "Tower: low key, gear down",
            "AWACS: request sort",
            "AWACS: vector to tanker",
            "AWACS: committing",
            "AWACS: fox three",
            "AWACS: splash one",
            "AWACS: missile, defending",
            "AWACS: request support",
            "AWACS: unable",
            "AWACS: winchester",
            "AWACS: bingo, RTB",
            "AWACS: say again",
            "minimum fuel",
            "CSAR: will pick up",
            "CSAR: pop smoke",
            "atis",
            "checkride"
        };

        // Spoken digit word map for converting spelled-out wind knots to statute MPH
        private static readonly Dictionary<string, int> WordToNum = new(StringComparer.OrdinalIgnoreCase)
        {
            ["zero"] = 0, ["one"] = 1, ["two"] = 2, ["three"] = 3, ["tree"] = 3,
            ["four"] = 4, ["fower"] = 4, ["five"] = 5, ["fife"] = 5, ["six"] = 6,
            ["seven"] = 7, ["eight"] = 8, ["nine"] = 9, ["niner"] = 9,
            ["ten"] = 10, ["eleven"] = 11, ["twelve"] = 12, ["thirteen"] = 13,
            ["fourteen"] = 14, ["fifteen"] = 15, ["sixteen"] = 16, ["seventeen"] = 17,
            ["eighteen"] = 18, ["nineteen"] = 19, ["twenty"] = 20, ["thirty"] = 30,
            ["forty"] = 40, ["fifty"] = 50
        };

        private static Assembly _dcsAsm;
        private static Type _progType;
        private static Type _afType;
        private static Type _twType;
        private static Type _whType;
        private static Type _itemType;
        private static Type _txType;
        private static Type _csType;

        private static FieldInfo _afTheatreField;
        private static FieldInfo _afNameField;
        private static FieldInfo _afUhfField;
        private static FieldInfo _afVhfField;
        private static FieldInfo _afOwnField;
        private static FieldInfo _afXField;
        private static FieldInfo _afZField;
        private static FieldInfo _afSideField;
        private static FieldInfo _progSoloField;
        private static FieldInfo _progCfgField;
        private static FieldInfo _progFieldsField;
        private static FieldInfo _progSrsField;
        private static FieldInfo _progSayQueueField;
        private static FieldInfo _progModsField;
        private static FieldInfo _progModulesField;
        private static FieldInfo _twFreqsField;
        private static FieldInfo _twCenterSectorsField;
        private static MethodInfo _progHeardMethod;
        private static MethodInfo _progHostMethod;
        private static MethodInfo _progCrewTxMethod;
        private static MethodInfo _progCurrentTelMethod;
        private static MethodInfo _progTowerForMethod;
        private static MethodInfo _progWindSayMethod;
        private static MethodInfo _progFieldQnhOfMethod;

        private static FieldInfo _whAllField;
        private static FieldInfo _whTopField;
        private static FieldInfo _whFitsField;
        private static FieldInfo _whFreqOfField;
        private static FieldInfo _whUntunedField;
        private static FieldInfo _whUpField;
        private static FieldInfo _whCenField;
        private static FieldInfo _whSendField;
        private static FieldInfo _whSuggestField;

        private static FieldInfo _txTextField;
        private static FieldInfo _txRoleField;
        private static FieldInfo _txStationField;
        private static FieldInfo _txStressField;
        private static FieldInfo _txVoiceField;
        private static FieldInfo _txUnitField;
        private static FieldInfo _txFreqsField;
        private static FieldInfo _txPrioField;
        private static FieldInfo _txPilotField;
        private static PropertyInfo _txRoleProp;
        private static PropertyInfo _txPilotProp;

        private static Array _stockWheelAll;
        private static Array _wwiiWheelAll;
        private static bool _wheelIsWwii;
        private static bool _hooked;
        private static string _origAltimeterUnit;
        private static bool? _origAirspaceWatch;
        private static volatile bool _commsQuiet = false;
        private static DateTime _lastPilotTowerReqUtc = DateTime.MinValue;

        public static void Install(Assembly targetAsm = null)
        {
            if (_hooked) return;
            _hooked = true;

            _dcsAsm = targetAsm;
            if (_dcsAsm == null)
            {
                foreach (var a in AppDomain.CurrentDomain.GetAssemblies())
                {
                    if (string.Equals(a.GetName().Name, "DcsAtc", StringComparison.OrdinalIgnoreCase))
                    {
                        _dcsAsm = a;
                        break;
                    }
                }
            }
            _dcsAsm ??= Assembly.Load("DcsAtc");

            _progType = _dcsAsm.GetType("DcsAtc.Program");
            _afType   = _dcsAsm.GetType("DcsAtc.Airfield");
            _twType   = _dcsAsm.GetType("DcsAtc.Tower");
            _whType   = _dcsAsm.GetType("DcsAtc.Wheel");
            _itemType = _dcsAsm.GetType("DcsAtc.Wheel+Item");
            _txType   = _dcsAsm.GetType("DcsAtc.Tx");
            _csType   = _dcsAsm.GetType("DcsAtc.CenterSector");

            BindingFlags allStatic = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
            BindingFlags allInst   = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

            _afTheatreField        = _afType?.GetField("Theatre", allStatic);
            _afNameField           = _afType?.GetField("Name", allInst);
            _afUhfField            = _afType?.GetField("Uhf", allInst);
            _afVhfField            = _afType?.GetField("Vhf", allInst);
            _afOwnField            = _afType?.GetField("Own", allInst);
            _afXField              = _afType?.GetField("X", allInst);
            _afZField              = _afType?.GetField("Z", allInst);
            _afSideField           = _afType?.GetField("Side", allInst);
            _progSoloField         = _progType?.GetField("Solo", allStatic);
            _progCfgField          = _progType?.GetField("Cfg", allStatic);
            _progFieldsField       = _progType?.GetField("Fields", allStatic);
            _progSrsField          = _progType?.GetField("Srs", allStatic);
            _progSayQueueField     = _progType?.GetField("SayQueue", allStatic);
            _progModsField         = _progType?.GetField("Mods", allStatic);
            _progModulesField      = _progType?.GetField("Modules", allStatic);
            _twFreqsField          = _twType?.GetField("Freqs", allStatic);
            _twCenterSectorsField  = _twType?.GetField("CenterSectors", allStatic);
            _progHeardMethod       = _progType?.GetMethod("Heard", allStatic);
            _progHostMethod        = _progType?.GetMethod("Host", allStatic);
            _progCrewTxMethod      = _progType?.GetMethod("CrewTx", allStatic);
            _progCurrentTelMethod  = _progType?.GetMethod("CurrentTel", allStatic);
            _progTowerForMethod    = _progType?.GetMethod("TowerFor", allStatic);
            _progWindSayMethod     = _progType?.GetMethod("WindSay", allStatic);
            _progFieldQnhOfMethod  = _progType?.GetMethod("FieldQnhOf", allStatic);

            _whAllField     = _whType?.GetField("All", allStatic);
            _whTopField     = _whType?.GetField("top", allStatic);
            _whFitsField    = _whType?.GetField("Fits", allStatic);
            _whFreqOfField  = _whType?.GetField("FreqOf", allStatic);
            _whUntunedField = _whType?.GetField("Untuned", allStatic);
            _whUpField      = _whType?.GetField("Up", allStatic);
            _whCenField     = _whType?.GetField("Cen", allStatic);
            _whSendField    = _whType?.GetField("send", allInst);
            _whSuggestField = _whType?.GetField("suggest", allInst);

            _txTextField    = _txType?.GetField("<Text>k__BackingField", allInst);
            _txRoleField    = _txType?.GetField("<Role>k__BackingField", allInst);
            _txStationField = _txType?.GetField("<Station>k__BackingField", allInst);
            _txStressField  = _txType?.GetField("<Stress>k__BackingField", allInst);
            _txVoiceField   = _txType?.GetField("<Voice>k__BackingField", allInst);
            _txUnitField    = _txType?.GetField("<Unit>k__BackingField", allInst);
            _txFreqsField   = _txType?.GetField("<Freqs>k__BackingField", allInst);
            _txPrioField    = _txType?.GetField("<Prio>k__BackingField", allInst);
            _txPilotField   = _txType?.GetField("<Pilot>k__BackingField", allInst);
            _txRoleProp     = _txType?.GetProperty("Role", allInst);
            _txPilotProp    = _txType?.GetProperty("Pilot", allInst);

            // Fast zero-flash path for --settings: build Settings form, surgically remove ONLY
            // the UPDATE section before Application.Run (0ms flash), and exit cleanly when closed.
            if (targetAsm == null && HasCommandLineArg("--settings"))
            {
                if (TryRunWarbirdsSettings())
                    Environment.Exit(0);
            }

            // Lower DCS-ATC & child processes (Piper TTS, Whisper, FFmpeg) to BelowNormal CPU priority
            // so 1-2s TTS bursts NEVER starve DCS / VR rendering frames!
            try { Process.GetCurrentProcess().PriorityClass = ProcessPriorityClass.BelowNormal; } catch { }

            try { CleanupLegacyCustomWheelFiles(); } catch { }
            try { InstallVoiceVocabulary(); } catch { }
            try { BuildWwiiWheelTree(); } catch { }
            try { InstallSayQueueInterceptor(); } catch { }
            try { SyncWheelAndDelegates(); } catch { }
            StartBackgroundSync();
        }

        private static void CleanupLegacyCustomWheelFiles()
        {
            try
            {
                string wheelDir = Path.Combine(Path.GetTempPath(), "DcsAtc-Wheel");
                if (!Directory.Exists(wheelDir)) return;
                string flag = Path.Combine(wheelDir, "warbirds.on");
                if (File.Exists(flag)) try { File.Delete(flag); } catch { }
                foreach (string f in Directory.GetFiles(wheelDir, "wb1944*.png"))
                    try { File.Delete(f); } catch { }
            }
            catch { }
        }

        /// <summary>
        /// Returns the live local player Pilot (Program.Host() from Program.Pilots when mission data is active,
        /// falling back to Program.Solo only when running without DCS mission telemetry).
        /// </summary>
        private static object GetActivePilot()
        {
            try
            {
                object host = _progHostMethod?.Invoke(null, null);
                if (host != null) return host;
            }
            catch { }
            return _progSoloField?.GetValue(null);
        }

        public static bool IsWwii()
        {
            try
            {
                string th = _afTheatreField?.GetValue(null) as string ?? "";
                if (WwiiTheatres.Contains(th)) return true;

                object solo = GetActivePilot();
                if (solo != null)
                {
                    FieldInfo tf = solo.GetType().GetField("Type", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                    string ac = tf?.GetValue(solo) as string ?? "";
                    if (!string.IsNullOrEmpty(ac) && WarbirdAcRegex.IsMatch(ac)) return true;
                }
            }
            catch { }
            return false;
        }

        private static void InstallVoiceVocabulary()
        {
            try
            {
                FieldInfo wordsField = _twType?.GetField("Words", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                if (wordsField?.GetValue(null) is Dictionary<string, string> words)
                {
                    // Map 1944 USAAF pilot voice phrases to DCS-ATC canonical keywords
                    words["takeoff"]       = "departure";
                    words["wheels"]        = "gear";
                    words["finals"]        = "final";
                    words["bandit"]        = "bogey";
                    words["bandits"]       = "bogey";
                    words["tallyho"]       = "tally";
                    words["field"]         = "airfield";
                    words["strip"]         = "airfield";
                    words["dispersal"]     = "parking";
                    words["injun"]         = "engine";
                    words["spectre"]       = "vector";
                    words["sole"]          = "soul";
                }
                FieldInfo notCsField = _twType?.GetField("NotCallsign", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                if (notCsField?.GetValue(null) is HashSet<string> notCs)
                {
                    notCs.Add("control");
                    notCs.Add("fighter");
                    notCs.Add("pattern");
                    notCs.Add("position");
                    notCs.Add("permission");
                    notCs.Add("takeoff");
                }
            }
            catch { }
        }

        private static Array _wheelAllArray;
        private static ConstructorInfo _itemCtor;
        private static PropertyInfo _itemLabelProp;
        private static PropertyInfo _itemTextProp;
        private static PropertyInfo _itemSubProp;
        private static int _generalIdx = -1;
        private static Array _baseGeneralSub;
        private static string _lastArrivalMenuSig = "";

        private static void BuildWwiiWheelTree()
        {
            if (_whAllField == null || _itemType == null) return;
            _wheelAllArray = _whAllField.GetValue(null) as Array;
            if (_wheelAllArray == null) return;

            _stockWheelAll = Array.CreateInstance(_itemType, _wheelAllArray.Length);
            Array.Copy(_wheelAllArray, _stockWheelAll, _wheelAllArray.Length);

            _itemCtor = _itemType.GetConstructor(
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance,
                null, new Type[] { typeof(string), typeof(string), _itemType.MakeArrayType() }, null);
            _itemLabelProp = _itemType.GetProperty("Label");
            _itemTextProp  = _itemType.GetProperty("Text");
            _itemSubProp   = _itemType.GetProperty("Sub");

            ConstructorInfo ctor = _itemCtor;
            PropertyInfo pLabel  = _itemLabelProp;
            PropertyInfo pText   = _itemTextProp;
            PropertyInfo pSub    = _itemSubProp;

            if (ctor == null || pLabel == null || pText == null || pSub == null) return;

            object TransformItem(object item)
            {
                string label = pLabel.GetValue(item) as string ?? "";
                string text  = pText.GetValue(item) as string;
                Array sub    = pSub.GetValue(item) as Array;

                if (WheelLabelMap.TryGetValue(label, out string wwiiLabel))
                    label = wwiiLabel;

                Array newSub = null;
                if (sub != null)
                {
                    List<object> list = new();
                    foreach (object child in sub)
                    {
                        string cText = pText.GetValue(child) as string ?? "";
                        if (!string.IsNullOrEmpty(cText) &&
                            (HiddenInWwii.Contains(cText) || cText.StartsWith("pan pan", StringComparison.OrdinalIgnoreCase)))
                            continue;
                        object tChild = TransformItem(child);
                        // Drop sub-menus whose children were all hidden in WWII mode (e.g. Pattern / Dead-Stick, PAN-PAN, Tactical/Combat)
                        Array tChildSub = pSub.GetValue(tChild) as Array;
                        if (string.IsNullOrEmpty(cText) && tChildSub != null && tChildSub.Length == 0)
                            continue;
                        list.Add(tChild);
                    }
                    newSub = Array.CreateInstance(_itemType, list.Count);
                    for (int i = 0; i < list.Count; i++) newSub.SetValue(list[i], i);
                }
                return ctor.Invoke(new object[] { label, text, newSub });
            }

            _wwiiWheelAll = Array.CreateInstance(_itemType, _stockWheelAll.Length);
            int groundIdx = -1, towerIdx = -1, approachIdx = -1, centerIdx = -1, awacsIdx = -1;
            for (int i = 0; i < _stockWheelAll.Length; i++)
            {
                object orig = _stockWheelAll.GetValue(i);
                string origLabel = pLabel.GetValue(orig) as string ?? "";
                object transformed = TransformItem(orig);
                _wwiiWheelAll.SetValue(transformed, i);
                if (string.Equals(origLabel, "Ground", StringComparison.OrdinalIgnoreCase)) groundIdx = i;
                else if (string.Equals(origLabel, "Tower", StringComparison.OrdinalIgnoreCase)) towerIdx = i;
                else if (string.Equals(origLabel, "Approach", StringComparison.OrdinalIgnoreCase)) approachIdx = i;
                else if (string.Equals(origLabel, "Center", StringComparison.OrdinalIgnoreCase)) centerIdx = i;
                else if (string.Equals(origLabel, "AWACS", StringComparison.OrdinalIgnoreCase)) awacsIdx = i;
                else if (string.Equals(origLabel, "Allgemein", StringComparison.OrdinalIgnoreCase) ||
                         string.Equals(origLabel, "General", StringComparison.OrdinalIgnoreCase))
                {
                    _generalIdx = i;
                    _baseGeneralSub = pSub.GetValue(transformed) as Array;
                }
            }

            object MakeItem(string lbl, string txt, Array subArr = null) =>
                ctor.Invoke(new object[] { lbl, txt, subArr });

            // Merge Ground + Approach (Control) commands directly into Tower (1944 single-station airfield ops)
            // Wheel.Fits automatically filters commands by flight phase & distance!
            if (towerIdx >= 0)
            {
                object gItem = groundIdx >= 0 ? _wwiiWheelAll.GetValue(groundIdx) : null;
                object tItem = _wwiiWheelAll.GetValue(towerIdx);
                object aItem = approachIdx >= 0 ? _wwiiWheelAll.GetValue(approachIdx) : null;
                Array gSub = gItem != null ? pSub.GetValue(gItem) as Array : null;
                Array tSub = pSub.GetValue(tItem) as Array;
                Array aSub = aItem != null ? pSub.GetValue(aItem) as Array : null;

                var mergedList = new List<object>();
                if (gSub != null) foreach (object x in gSub) mergedList.Add(x);
                // Simplified 1944 USAAF Airborne Tower calls (Clear of Traffic, Inbound check-in, and Landing Clearance)
                mergedList.Add(MakeItem("Clear of Traffic", "WarbirdsAir: runway_clear"));
                mergedList.Add(MakeItem("Inbound", "WarbirdsAir: inbound"));
                mergedList.Add(MakeItem("Request Permission to Land", "WarbirdsAir: request_landing"));
                mergedList.Add(MakeItem("Clear Comms (Quiet)", "WarbirdsAction: clear_comms"));
                if (tSub != null) foreach (object x in tSub) mergedList.Add(x);
                if (aSub != null) foreach (object x in aSub) mergedList.Add(x);

                Array merged = Array.CreateInstance(_itemType, mergedList.Count);
                for (int k = 0; k < mergedList.Count; k++) merged.SetValue(mergedList[k], k);

                string tLabel = pLabel.GetValue(tItem) as string ?? "Tower";
                string tText  = pText.GetValue(tItem) as string;
                _wwiiWheelAll.SetValue(MakeItem(tLabel, tText, merged), towerIdx);

                // Hide the spare Approach slot completely (non-null hidden Text so Wheel.ModOk & Wheel.Fits both reject it;
                // an empty Sub with null Text would be treated by DcsAtc.Wheel as a dynamic airfield picker!)
                if (approachIdx >= 0)
                {
                    _wwiiWheelAll.SetValue(MakeItem("Control", "Tanker: hidden", null), approachIdx);
                }
            }

            // Reuse spare Ground slot for 1944 USAAF Crew Chief (Ground Crew)
            if (groundIdx >= 0)
            {
                var crewDefs = new (string Label, string Text)[]
                {
                    ("Rearm & Refuel",        "WarbirdsCrew: rearm"),
                    ("Request Repair",        "WarbirdsCrew: repair"),
                    ("Wheel Chocks — Place",  "WarbirdsCrew: chocks_on"),
                    ("Wheel Chocks — Remove", "WarbirdsCrew: chocks_off"),
                    ("Ground Power — On",     "WarbirdsCrew: power_on"),
                    ("Ground Power — Off",    "WarbirdsCrew: power_off")
                };
                Array crewSub = Array.CreateInstance(_itemType, crewDefs.Length);
                for (int k = 0; k < crewDefs.Length; k++)
                    crewSub.SetValue(MakeItem(crewDefs[k].Label, crewDefs[k].Text), k);
                _wwiiWheelAll.SetValue(MakeItem("Crew Chief", null, crewSub), groundIdx);
            }

            // Reuse spare Center slot for 1944 USAAF Flight / Wingman commands
            if (centerIdx >= 0)
            {
                var flightDefs = new (string Label, string Text)[]
                {
                    ("Rejoin Formation",         "WarbirdsFlight: 5;wMsgLeaderJoinUp"),
                    ("Cover Me",                 "WarbirdsFlight: 5;wMsgLeaderCoverMe"),
                    ("Engage Bandits",           "WarbirdsFlight: 5;wMsgLeaderEngageBandits"),
                    ("Attack My Target",         "WarbirdsFlight: 5;wMsgLeaderEngageMyTarget"),
                    ("Attack Ground Targets",    "WarbirdsFlight: 5;wMsgLeaderEngageGroundTargets"),
                    ("Finger Four",              "WarbirdsFlight: 5;wMsgLeaderFingerFour"),
                    ("Return to Base",           "WarbirdsFlight: 5;wMsgLeaderReturnToBase")
                };
                Array flightSub = Array.CreateInstance(_itemType, flightDefs.Length);
                for (int k = 0; k < flightDefs.Length; k++)
                    flightSub.SetValue(MakeItem(flightDefs[k].Label, flightDefs[k].Text), k);
                _wwiiWheelAll.SetValue(MakeItem("Flight / Wingman", null, flightSub), centerIdx);
            }

            // Add on-demand Ground Target Report to Fighter Control (Channel C) right after Request Bandit Dope
            if (awacsIdx >= 0)
            {
                object awItem = _wwiiWheelAll.GetValue(awacsIdx);
                Array awSub = pSub.GetValue(awItem) as Array;
                var awList = new List<object>();
                bool inserted = false;
                if (awSub != null)
                {
                    foreach (object x in awSub)
                    {
                        awList.Add(x);
                        string xLbl = pLabel.GetValue(x) as string ?? "";
                        if (!inserted && string.Equals(xLbl, "Request Bandit Dope", StringComparison.OrdinalIgnoreCase))
                        {
                            awList.Add(MakeItem("Request Vector Home", "WarbirdsGci: vector_home"));
                            awList.Add(MakeItem("Ground Target Report", "WarbirdsGci: ground_report"));
                            awList.Add(MakeItem("Request Target Smoke", "WarbirdsGci: target_smoke"));
                            awList.Add(MakeItem("Request Target Flare", "WarbirdsGci: target_flare"));
                            awList.Add(MakeItem("Request Arrival Flare", "WarbirdsGci: arrival_flare"));
                            inserted = true;
                        }
                    }
                }
                if (!inserted)
                {
                    awList.Add(MakeItem("Request Vector Home", "WarbirdsGci: vector_home"));
                    awList.Add(MakeItem("Ground Target Report", "WarbirdsGci: ground_report"));
                    awList.Add(MakeItem("Request Target Smoke", "WarbirdsGci: target_smoke"));
                    awList.Add(MakeItem("Request Target Flare", "WarbirdsGci: target_flare"));
                    awList.Add(MakeItem("Request Arrival Flare", "WarbirdsGci: arrival_flare"));
                }
                awList.Add(MakeItem("Clear Comms (Quiet)", "WarbirdsGci: clear_comms"));
                Array newAwSub = Array.CreateInstance(_itemType, awList.Count);
                for (int k = 0; k < awList.Count; k++) newAwSub.SetValue(awList[k], k);
                _wwiiWheelAll.SetValue(MakeItem("Fighter Control", null, newAwSub), awacsIdx);
            }
        }

        public static void SyncWheelAndDelegates()
        {
            try
            {
                bool wwii = IsWwii();
                if (_wheelAllArray != null && _stockWheelAll != null && _wwiiWheelAll != null)
                {
                    if (wwii && !_wheelIsWwii)
                    {
                        Array.Copy(_wwiiWheelAll, _wheelAllArray, _wheelAllArray.Length);
                        _whTopField?.SetValue(null, Array.CreateInstance(_itemType, 0));
                        _wheelIsWwii = true;
                    }
                    else if (!wwii && _wheelIsWwii)
                    {
                        Array.Copy(_stockWheelAll, _wheelAllArray, _wheelAllArray.Length);
                        _whTopField?.SetValue(null, Array.CreateInstance(_itemType, 0));
                        _wheelIsWwii = false;
                    }
                }

                // Sync Program.Cfg: Frequencies aliases & USAAF inHg Altimeter setting
                object cfg = _progCfgField?.GetValue(null);
                if (cfg != null)
                {
                    PropertyInfo pFreqs = cfg.GetType().GetProperty("Frequencies");
                    if (pFreqs?.GetValue(cfg) is Dictionary<string, double> freqs)
                    {
                        foreach (var kv in TopLabelToRole)
                        {
                            if (freqs.TryGetValue(kv.Value, out double mhz))
                                freqs[kv.Key] = mhz;
                        }
                    }

                    // Force inches of mercury (inHg) in WWII mode; restore original in modern mode
                    PropertyInfo pAlt = cfg.GetType().GetProperty("AltimeterUnit");
                    if (pAlt != null && pAlt.CanWrite)
                    {
                        string cur = pAlt.GetValue(cfg) as string ?? "auto";
                        if (_origAltimeterUnit == null) _origAltimeterUnit = cur;
                        if (wwii && !string.Equals(cur, "inhg", StringComparison.OrdinalIgnoreCase))
                            pAlt.SetValue(cfg, "inhg");
                        else if (!wwii && _origAltimeterUnit != null && !string.Equals(cur, _origAltimeterUnit, StringComparison.OrdinalIgnoreCase))
                            pAlt.SetValue(cfg, _origAltimeterUnit);
                    }

                    // Ensure DebugLog is active in WWII mode so hands-free voice commands always receive Whisper output
                    if (wwii)
                    {
                        PropertyInfo pDbg = cfg.GetType().GetProperty("DebugLog");
                        if (pDbg != null && pDbg.CanWrite && pDbg.GetValue(cfg) is bool dbgOn && !dbgOn)
                            pDbg.SetValue(cfg, true);
                    }

                    // Disable modern AirspaceWatch radar separation in WWII mode (eliminates wingman Traffic Alerts); restore for jets
                    PropertyInfo pAirWatch = cfg.GetType().GetProperty("AirspaceWatch");
                    if (pAirWatch != null && pAirWatch.CanWrite && pAirWatch.GetValue(cfg) is bool curAw)
                    {
                        if (_origAirspaceWatch == null) _origAirspaceWatch = curAw;
                        if (wwii && curAw)
                            pAirWatch.SetValue(cfg, false);
                        else if (!wwii && _origAirspaceWatch != null && curAw != _origAirspaceWatch.Value)
                            pAirWatch.SetValue(cfg, _origAirspaceWatch.Value);
                    }

                    if (!wwii) _commsQuiet = false;
                }

                // Wrap Wheel.FreqOf if not already wrapped
                if (_whFreqOfField?.GetValue(null) is Func<string, double?> curFreqOf && curFreqOf.Method.DeclaringType != typeof(WarbirdsRuntime))
                {
                    var origFreqOf = curFreqOf;
                    Func<string, double?> wrappedFreqOf = (string label) =>
                    {
                        if (TopLabelToRole.TryGetValue(label ?? "", out string role))
                            return origFreqOf(role);
                        return origFreqOf(label);
                    };
                    _whFreqOfField.SetValue(null, wrappedFreqOf);
                }

                // Wrap Wheel.Untuned if not already wrapped
                if (_whUntunedField?.GetValue(null) is Func<string, double, bool> curUntuned && curUntuned.Method.DeclaringType != typeof(WarbirdsRuntime))
                {
                    var origUntuned = curUntuned;
                    Func<string, double, bool> wrappedUntuned = (string label, double mhz) =>
                    {
                        if (string.Equals(label, "Crew Chief", StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(label, "Flight / Wingman", StringComparison.OrdinalIgnoreCase))
                            return false;
                        if (TopLabelToRole.TryGetValue(label ?? "", out string role))
                            return origUntuned(role, mhz);
                        return origUntuned(label, mhz);
                    };
                    _whUntunedField.SetValue(null, wrappedUntuned);
                }

                // Wrap Wheel.Up and Wheel.Cen so Tanker and Center never show on the WWII radial wheel
                if (_whUpField?.GetValue(null) is Func<ValueTuple<bool, bool>> curUp && curUp.Method.DeclaringType != typeof(WarbirdsRuntime))
                {
                    var origUp = curUp;
                    Func<ValueTuple<bool, bool>> wrappedUp = () =>
                    {
                        var u = origUp();
                        return IsWwii() ? (u.Item1, false) : u;
                    };
                    _whUpField.SetValue(null, wrappedUp);
                }

                if (_whCenField?.GetValue(null) is Func<bool> curCen && curCen.Method.DeclaringType != typeof(WarbirdsRuntime))
                {
                    var origCen = curCen;
                    Func<bool> wrappedCen = () => IsWwii() || origCen();
                    _whCenField.SetValue(null, wrappedCen);
                }

                // Wrap Wheel.Fits so modern items, Crew Chief (ground), and Flight/Wingman filter cleanly
                if (_whFitsField?.GetValue(null) is Func<Func<string, bool>> curFits && curFits.Method.DeclaringType != typeof(WarbirdsRuntime))
                {
                    var origFits = curFits;
                    Func<Func<string, bool>> wrappedFits = () =>
                    {
                        var pred = origFits();
                        if (!IsWwii()) return pred;
                        return (string text) =>
                        {
                            if (!string.IsNullOrEmpty(text))
                            {
                                if (text.StartsWith("WarbirdsCrew:", StringComparison.OrdinalIgnoreCase))
                                    return IsOnGround();
                                if (text.StartsWith("WarbirdsAir:", StringComparison.OrdinalIgnoreCase))
                                {
                                    if (IsOnGround()) return false;
                                    // Hide departure "Clear of Traffic" once called or once inbound/landing so arrival menu stays crystal clear
                                    if (text.Equals("WarbirdsAir: runway_clear", StringComparison.OrdinalIgnoreCase) &&
                                        (_departedCalled || IsLandingOrRollout() || (_inboundCheckedAf != null && (DateTime.UtcNow - _inboundCheckedAtUtc).TotalMinutes < 10.0)))
                                        return false;
                                    return true;
                                }
                                if (text.StartsWith("WarbirdsGci:", StringComparison.OrdinalIgnoreCase))
                                {
                                    if (_whUpField?.GetValue(null) is Func<ValueTuple<bool, bool>> up && !up().Item1)
                                        return false;
                                    return true;
                                }
                                if (text.StartsWith("WarbirdsFlight:", StringComparison.OrdinalIgnoreCase) ||
                                    text.StartsWith("WarbirdsDest:", StringComparison.OrdinalIgnoreCase) ||
                                    text.StartsWith("WarbirdsAction:", StringComparison.OrdinalIgnoreCase))
                                    return true;
                                if (HiddenInWwii.Contains(text)) return false;
                                if (text.StartsWith("Tanker:", StringComparison.OrdinalIgnoreCase) ||
                                    text.StartsWith("Center:", StringComparison.OrdinalIgnoreCase))
                                    return false;
                                if (text.StartsWith("AWACS:", StringComparison.OrdinalIgnoreCase))
                                {
                                    if (_whUpField?.GetValue(null) is Func<ValueTuple<bool, bool>> up && !up().Item1)
                                        return false;
                                }
                            }
                            return pred != null ? pred(text) : true;
                        };
                    };
                    _whFitsField.SetValue(null, wrappedFits);
                }

                WrapWheelSend();
                PollVoiceCrewAndWing(wwii);
                SyncAudioFlag(wwii);
                SyncKneeboardPages(wwii);
                SyncWarclockContext(wwii);
                SyncCrystals(wwii);
                SyncArrivalMenu(wwii);
                CheckShortFinalConfirmFlare(wwii);
                PollImportantTowerChatter(wwii);
            }
            catch { }
        }

        // --------------------------------------------------------------------
        // 1944 SCR-522 Crystal-Sync (Ch A = Home, Ch B = Dest, Ch C = GCI)
        // --------------------------------------------------------------------
        private static readonly DateTime _startupUtc = DateTime.UtcNow;
        private static DateTime _crystalFileUtc = DateTime.MinValue;
        private static string _crystalHomeName = "";
        private static string _crystalDestName = "";
        private static int _crystalSide = 2;
        private static double _chA, _chB, _chC, _chD;
        private static object _boundHomeAf, _boundDestAf, _manualDestAf;
        private static double _boundChA, _boundChB, _boundChC;
        private static bool _sameFreqHandedToDest;
        private static double? _origAwacsFreq;
        private static readonly Dictionary<object, Dictionary<string, double[]>> _origAfOwn = new();
        private static readonly Dictionary<object, double> _origAfVhf = new();
        private static readonly Dictionary<object, double> _origAfUhf = new();
        private static readonly HashSet<object> _conflictShiftedAfs = new();
        private static readonly string[] TowerRoles = { "Ground", "Tower", "Departure", "Approach" };

        // Optional Warclock 1944 dynamic campaign bridge (populated only when DcsAtc-Warclock.txt is fresh)
        private static DateTime _wcFileUtc = DateTime.MinValue;
        private static DateTime _wcLastPollUtc = DateTime.MinValue;
        private static bool _wcActive;
        private static string _wcTask = "";
        private static string _wcTargetName = "";
        private static double _wcTargetX, _wcTargetZ;
        private static string _wcFlak = "";
        private static int _wcRadarsAlive, _wcRadarsTotal;
        private static bool _wcHomeCarrier;
        private static bool _wcNightLights;
        private static string _wcCarrierName = "";
        private static double _wcCarrierX, _wcCarrierZ, _wcCarrierHdg;
        private static readonly HashSet<string> _wcClosedAirfields = new(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, int> _wcAirfieldSides = new(StringComparer.OrdinalIgnoreCase);

        private static void ClearWarclockContext()
        {
            _wcActive = false;
            _wcTask = "";
            _wcTargetName = "";
            _wcTargetX = _wcTargetZ = 0;
            _wcFlak = "";
            _wcRadarsAlive = _wcRadarsTotal = 0;
            _wcHomeCarrier = false;
            _wcNightLights = false;
            _wcCarrierName = "";
            _wcCarrierX = _wcCarrierZ = _wcCarrierHdg = 0;
            _wcClosedAirfields.Clear();
            _wcAirfieldSides.Clear();
        }

        private static void SyncWarclockContext(bool wwii)
        {
            try
            {
                if (!wwii)
                {
                    if (_wcActive) ClearWarclockContext();
                    return;
                }
                DateTime now = DateTime.UtcNow;
                if ((now - _wcLastPollUtc).TotalSeconds < 2.0) return;
                _wcLastPollUtc = now;

                string tmpRoot = Path.GetTempPath();
                string[] candidates = new[]
                {
                    Path.Combine(tmpRoot, "DCS", "DcsAtc-Warclock.txt"),
                    Path.Combine(tmpRoot, "DCS.openbeta", "DcsAtc-Warclock.txt"),
                    Path.Combine(tmpRoot, "DcsAtc-Warclock.txt")
                };
                string path = null;
                DateTime mtime = DateTime.MinValue;
                foreach (string c in candidates)
                {
                    if (File.Exists(c))
                    {
                        DateTime t = File.GetLastWriteTimeUtc(c);
                        if (t > mtime) { mtime = t; path = c; }
                    }
                }
                if (path == null || mtime < _startupUtc.AddMinutes(-10))
                {
                    if (_wcActive) ClearWarclockContext();
                    return;
                }
                if (mtime == _wcFileUtc && _wcActive) return;

                _wcFileUtc = mtime;
                ClearWarclockContext();
                foreach (string raw in File.ReadAllLines(path))
                {
                    int eq = raw.IndexOf('=');
                    if (eq <= 0) continue;
                    string k = raw.Substring(0, eq).Trim().ToUpperInvariant();
                    string v = raw.Substring(eq + 1).Trim();
                    switch (k)
                    {
                        case "ACTIVE": _wcActive = v == "1"; break;
                        case "TASK": _wcTask = v; break;
                        case "TARGET_NAME": _wcTargetName = v; break;
                        case "TARGET_X": double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out _wcTargetX); break;
                        case "TARGET_Z": double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out _wcTargetZ); break;
                        case "FLAK": _wcFlak = v; break;
                        case "RADARS_ALIVE": int.TryParse(v, out _wcRadarsAlive); break;
                        case "RADARS_TOTAL": int.TryParse(v, out _wcRadarsTotal); break;
                        case "HOME_CARRIER": _wcHomeCarrier = v == "1"; break;
                        case "NIGHT_LIGHTS": _wcNightLights = v == "1"; break;
                        case "CARRIER_NAME": _wcCarrierName = v; break;
                        case "CARRIER_X": double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out _wcCarrierX); break;
                        case "CARRIER_Z": double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out _wcCarrierZ); break;
                        case "CARRIER_HDG": double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out _wcCarrierHdg); break;
                        case "CLOSED_AF":
                            foreach (string n in v.Split('|', StringSplitOptions.RemoveEmptyEntries))
                                _wcClosedAirfields.Add(n.Trim());
                            break;
                        case "SIDE_AF":
                            foreach (string item in v.Split(';', StringSplitOptions.RemoveEmptyEntries))
                            {
                                int sep = item.LastIndexOf('=');
                                if (sep > 0 && int.TryParse(item.Substring(sep + 1), out int s))
                                    _wcAirfieldSides[item.Substring(0, sep).Trim()] = s;
                            }
                            break;
                    }
                }
            }
            catch { }
        }

        private static bool MatchesAnyCrystal(double f, double[] crystals)
        {
            if (f <= 0 || crystals == null) return false;
            foreach (double c in crystals)
                if (c > 0 && Math.Abs(f - c) < 0.006) return true;
            return false;
        }

        private static void ClearConflictingCrystalFreqs(IList fields, object homeAf, object destAf)
        {
            if (fields == null || _afVhfField == null || _afOwnField == null) return;
            double[] crystals = new[] { _chA, _chB, _chC, _chD };
            bool anyCrystal = false;
            foreach (double c in crystals) if (c > 0) { anyCrystal = true; break; }
            if (!anyCrystal) return;

            foreach (object af in fields)
            {
                if (af == null || ReferenceEquals(af, homeAf) || ReferenceEquals(af, destAf)) continue;

                double vhf = Convert.ToDouble(_afVhfField.GetValue(af));
                var own = _afOwnField.GetValue(af) as Dictionary<string, double[]>;
                bool vhfHit = MatchesAnyCrystal(vhf, crystals);
                bool ownHit = false;
                if (own != null)
                {
                    foreach (var kv in own)
                    {
                        if (kv.Value == null) continue;
                        foreach (double f in kv.Value)
                            if (MatchesAnyCrystal(f, crystals)) { ownHit = true; break; }
                        if (ownHit) break;
                    }
                }
                if (!vhfHit && !ownHit) continue;

                if (!_origAfVhf.ContainsKey(af)) _origAfVhf[af] = vhf;
                if (own != null && !_origAfOwn.ContainsKey(af))
                {
                    var snap = new Dictionary<string, double[]>(StringComparer.OrdinalIgnoreCase);
                    foreach (var kv in own) snap[kv.Key] = (double[])kv.Value.Clone();
                    _origAfOwn[af] = snap;
                }

                // Shift conflicting stock VHF (e.g. Abbeville Drucat 118.05 vs Cardonville Ch A 118.05)
                // to a clean non-crystal standby frequency so it NEVER hijacks the cockpit SCR-522 crystal!
                if (vhfHit)
                {
                    double shifted = vhf + 0.025;
                    while (MatchesAnyCrystal(shifted, crystals)) shifted += 0.025;
                    _afVhfField.SetValue(af, Math.Round(shifted, 3));
                }

                if (own != null && ownHit)
                {
                    var keys = new List<string>(own.Keys);
                    foreach (string k in keys)
                    {
                        var arr = own[k];
                        if (arr == null) continue;
                        var filtered = new List<double>();
                        foreach (double f in arr)
                            if (!MatchesAnyCrystal(f, crystals)) filtered.Add(f);
                        own[k] = filtered.ToArray();
                    }
                }
                _conflictShiftedAfs.Add(af);
            }
        }

        private static void StripWwiiUhf(IList fields)
        {
            if (fields == null || fields.Count == 0 || _afUhfField == null) return;
            // Scan all fields (~90 items, <0.05 ms) so a mission reload can NEVER leave a UHF freq
            // (like Funtington 251.0) active and hijacking the player's idle SRS Expansion UHF radio!
            foreach (object af in fields)
            {
                if (af == null) continue;
                double uhf = Convert.ToDouble(_afUhfField.GetValue(af));
                if (uhf > 0)
                {
                    if (!_origAfUhf.ContainsKey(af)) _origAfUhf[af] = uhf;
                    _afUhfField.SetValue(af, 0.0);
                }

                if (_afOwnField?.GetValue(af) is Dictionary<string, double[]> own)
                {
                    bool ownHasUhf = false;
                    foreach (var kv in own)
                    {
                        if (kv.Value == null) continue;
                        foreach (double f in kv.Value)
                            if (f >= 200.0) { ownHasUhf = true; break; }
                        if (ownHasUhf) break;
                    }
                    if (ownHasUhf)
                    {
                        if (!_origAfOwn.ContainsKey(af))
                        {
                            var snap = new Dictionary<string, double[]>(StringComparer.OrdinalIgnoreCase);
                            foreach (var kv in own) snap[kv.Key] = (double[])kv.Value.Clone();
                            _origAfOwn[af] = snap;
                        }
                        var keys = new List<string>(own.Keys);
                        foreach (string k in keys)
                        {
                            var arr = own[k];
                            if (arr == null) continue;
                            var filtered = new List<double>();
                            foreach (double f in arr)
                                if (f < 200.0) filtered.Add(f);
                            own[k] = filtered.ToArray();
                        }
                    }
                }
            }
        }

        private static void RestoreAllUhf()
        {
            if (_afUhfField == null || _origAfUhf.Count == 0) return;
            foreach (var kv in _origAfUhf)
            {
                try { _afUhfField.SetValue(kv.Key, kv.Value); } catch { }
            }
            _origAfUhf.Clear();
        }

        private static bool HasCrystalFreq(object af, double freq)
        {
            if (af == null || freq <= 0 || _afOwnField == null || _afVhfField == null) return true;
            double vhf = Convert.ToDouble(_afVhfField.GetValue(af));
            if (Math.Abs(vhf - freq) > 0.001) return false;
            if (_afOwnField.GetValue(af) is Dictionary<string, double[]> own &&
                own.TryGetValue("Tower", out var arr) && arr != null)
            {
                foreach (double f in arr)
                    if (Math.Abs(f - freq) < 0.001) return true;
            }
            return false;
        }

        private static DateTime _lastFieldSweepUtc = DateTime.MinValue;
        private static object _lastFieldsRef = null;
        private static int _lastFieldsCount = -1;

        private static void SyncCrystals(bool wwii)
        {
            try
            {
                if (!wwii)
                {
                    ClearCrystalBindings();
                    RestoreAllUhf();
                    RestoreModsIfPatched();
                    return;
                }

                IList fields = _progFieldsField?.GetValue(null) as IList;
                bool fieldsReplaced = !ReferenceEquals(fields, _lastFieldsRef) || (fields?.Count ?? -1) != _lastFieldsCount;
                bool periodicSweep = fieldsReplaced || (DateTime.UtcNow - _lastFieldSweepUtc).TotalSeconds >= 5.0;
                if (periodicSweep)
                {
                    _lastFieldsRef = fields;
                    _lastFieldsCount = fields?.Count ?? -1;
                    _lastFieldSweepUtc = DateTime.UtcNow;
                    // 1944 WWII warbirds have NO UHF (225-399 MHz) radio; strip fake UHF freqs
                    // so an idle SRS Expansion UHF radio (e.g. 251.0) never hijacks the active airfield
                    StripWwiiUhf(fields);
                }

                string tmpRoot = Path.GetTempPath();
                string[] candidates = new[]
                {
                    Path.Combine(tmpRoot, "DCS", "DcsAtc-WarbirdsCrystals.txt"),
                    Path.Combine(tmpRoot, "DCS.openbeta", "DcsAtc-WarbirdsCrystals.txt"),
                    Path.Combine(tmpRoot, "DcsAtc-WarbirdsCrystals.txt")
                };
                string path = null;
                DateTime mtime = DateTime.MinValue;
                foreach (string c in candidates)
                {
                    if (File.Exists(c))
                    {
                        DateTime t = File.GetLastWriteTimeUtc(c);
                        if (t > mtime) { mtime = t; path = c; }
                    }
                }
                if (path == null) return;
                // Ignore stale files from previous sessions (keeps public MP servers untouched)
                if (mtime < _startupUtc.AddMinutes(-10)) return;

                if (mtime != _crystalFileUtc)
                {
                    _crystalFileUtc = mtime;
                    _crystalHomeName = "";
                    _crystalDestName = "";
                    _manualDestAf = null;
                    _departedCalled = false;
                    _commsQuiet = false;
                    _spokenTowerTrafficEvents.Clear();
                    _proactiveTowerCount = 0;
                    _clearCommsHintShown = false;
                    _nightFlareAnnounced = false;
                    _lastProactiveTowerUtc = DateTime.UtcNow.AddSeconds(-25);
                    _mergedQuietUntilUtc = DateTime.MinValue;
                    _sameFreqHandedToDest = false;
                    _inboundCheckedAf = null;
                    _emergencyLockedAf = null;
                    _landingClearedAtUtc = DateTime.MinValue;
                    _shortFinalFlareAf = null;
                    _shortFinalFlareFired = false;
                    _lastSyncedWingFreqMhz = 0;
                    _chA = _chB = _chC = _chD = 0;

                    // Plane switch / respawn (e.g. RAlt+J into a wingman): clear any stale Mayday
                    // emergency flag and previous Pinned airfield so old emergency/Ch B locks don't carry over!
                    ClearPilotEmergencyState(GetActivePilot(), clearPin: true);

                    foreach (string raw in File.ReadAllLines(path))
                    {
                        int eq = raw.IndexOf('=');
                        if (eq <= 0) continue;
                        string k = raw.Substring(0, eq).Trim().ToUpperInvariant();
                        string v = raw.Substring(eq + 1).Trim();
                        switch (k)
                        {
                            case "HOME": _crystalHomeName = v; break;
                            case "DEST": _crystalDestName = v; break;
                            case "SIDE": int.TryParse(v, out _crystalSide); break;
                            case "A": double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out _chA); break;
                            case "B": double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out _chB); break;
                            case "C": double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out _chC); break;
                            case "D": double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out _chD); break;
                        }
                    }
                }

                if (_chA <= 0 && _chB <= 0 && _chC <= 0) return;

                object homeAf = FindFieldByName(fields, _crystalHomeName);
                object destAf = ResolveDestAirfield(fields, homeAf);

                // Reset departure flag once back on the ground so next takeoff gets "Clear of Traffic" again
                if (_departedCalled && IsOnGround())
                    _departedCalled = false;

                // When Channel A and Channel B share the exact same cockpit frequency (e.g. both 124.00 MHz),
                // give that frequency EXCLUSIVELY to one airfield at a time so Home (Ch A) can NEVER hijack
                // Arrival (Ch B) calls after departure!
                bool sameFreqAB = _chA > 0 && _chB > 0 && Math.Abs(_chA - _chB) < 0.005;
                bool farFromHome = !IsOnGround() && homeAf != null && TryGetPlayerPos(out double pxH, out double pzH) &&
                                   GetDistanceNmToAirfield(homeAf, pxH, pzH) > 3.0;
                bool handoffToDest = sameFreqAB && destAf != null && !ReferenceEquals(destAf, homeAf) &&
                                     (_departedCalled || _inboundCheckedAf != null || _emergencyLockedAf != null || farFromHome);

                object activeHome = (sameFreqAB && handoffToDest) ? null : homeAf;
                object activeDest = (sameFreqAB && !handoffToDest) ? null : destAf;

                bool afChanged = !ReferenceEquals(homeAf, _boundHomeAf) ||
                                 !ReferenceEquals(destAf, _boundDestAf) ||
                                 handoffToDest != _sameFreqHandedToDest ||
                                 Math.Abs(_chA - _boundChA) > 0.001 ||
                                 Math.Abs(_chB - _boundChB) > 0.001 ||
                                 (activeHome != null && _chA > 0 && !HasCrystalFreq(activeHome, _chA)) ||
                                 (activeDest != null && !ReferenceEquals(activeDest, activeHome) && _chB > 0 && !HasCrystalFreq(activeDest, _chB));

                if (afChanged)
                {
                    if (!ReferenceEquals(_boundHomeAf, activeHome)) RestoreAirfieldOwn(_boundHomeAf);
                    if (!ReferenceEquals(_boundDestAf, activeDest) && !ReferenceEquals(_boundDestAf, activeHome)) RestoreAirfieldOwn(_boundDestAf);
                    if (activeHome == null && homeAf != null) RestoreAirfieldOwn(homeAf);
                    if (activeDest == null && destAf != null && !ReferenceEquals(destAf, homeAf)) RestoreAirfieldOwn(destAf);

                    if (activeHome != null && _chA > 0)
                    {
                        if (ReferenceEquals(activeHome, activeDest) && _chB > 0 && Math.Abs(_chB - _chA) > 0.001)
                            ApplyCrystalFreqsToAirfield(activeHome, new double[] { _chA, _chB });
                        else
                            ApplyCrystalFreqsToAirfield(activeHome, new double[] { _chA });
                    }

                    if (activeDest != null && !ReferenceEquals(activeDest, activeHome) && _chB > 0)
                    {
                        ApplyCrystalFreqsToAirfield(activeDest, new double[] { _chB });
                    }

                    // Ensure NO other airfield on the map (including Home when handed off to Dest on the same freq!)
                    // holds a conflicting stock VHF freq!
                    ClearConflictingCrystalFreqs(fields, activeHome, activeDest);

                    bool logChange = !ReferenceEquals(homeAf, _boundHomeAf) || !ReferenceEquals(destAf, _boundDestAf) || Math.Abs(_chA - _boundChA) > 0.001 || Math.Abs(_chB - _boundChB) > 0.001;
                    _boundHomeAf = homeAf;
                    _boundDestAf = destAf;
                    _boundChA = _chA;
                    _boundChB = _chB;
                    _sameFreqHandedToDest = handoffToDest;

                    EnsureSrsListening(_chA, _chB, _chC);
                    if (logChange) LogCrystalSync(homeAf, destAf);
                }
                else if (periodicSweep)
                {
                    // Guard against DCS-ATC reloading airfields mid-session and restoring conflicting stock VHF (every 5s)
                    ClearConflictingCrystalFreqs(fields, activeHome, activeDest);
                }

                bool gciNeedsSync = _chC > 0 && (Math.Abs(_chC - _boundChC) > 0.001 || !HasCrystalGciFreq(_chC));
                if (gciNeedsSync)
                {
                    bool gciChanged = Math.Abs(_chC - _boundChC) > 0.001;
                    ApplyCrystalGciFreq(_chC);
                    _boundChC = _chC;
                    EnsureSrsListening(_chA, _chB, _chC, force: true);
                    if (gciChanged) LogCrystalSync(homeAf, destAf);
                    else
                    {
                        try
                        {
                            string log = Path.Combine(AppContext.BaseDirectory, "atc-log.txt");
                            File.AppendAllText(log, $"[Warbirds] Re-synced Channel C (Fighter Control) -> {_chC:F2} MHz after settings reload\r\n");
                        }
                        catch { }
                    }
                }

                // Keep player's AI wingmen tuned to the player's active combat channel (Ch C or Ch D)
                // so real DCS wingman responses ("Two, roger", "Three, unable", "Two, engaging") are heard natively!
                SyncFlightWingmenFreqIfNeeded();
            }
            catch { }
        }

        private static double _lastSyncedWingFreqMhz = 0;

        private static void WriteDcsWingFreq(double freqMhz)
        {
            try
            {
                if (freqMhz < 100.0 || freqMhz > 400.0) return;
                if (Math.Abs(_lastSyncedWingFreqMhz - freqMhz) < 0.005) return;
                _lastSyncedWingFreqMhz = freqMhz;
                string payload = freqMhz.ToString("F3", CultureInfo.InvariantCulture) + "\n";
                string tmpRoot = Path.GetTempPath();
                string dcsTmp = Path.Combine(tmpRoot, "DCS");
                if (Directory.Exists(dcsTmp))
                    File.WriteAllText(Path.Combine(dcsTmp, "DcsAtc-WarbirdsWingFreq.txt"), payload);
                string obTmp = Path.Combine(tmpRoot, "DCS.openbeta");
                if (Directory.Exists(obTmp))
                    File.WriteAllText(Path.Combine(obTmp, "DcsAtc-WarbirdsWingFreq.txt"), payload);
            }
            catch { }
        }

        private static void SyncFlightWingmenFreqIfNeeded()
        {
            try
            {
                object solo = GetActivePilot();
                if (solo == null) return;
                double[] active = GetPlayerActiveVhfFreqs(solo);
                if (active.Length == 0) return;
                double tuned = active[0];
                bool onChC = _chC > 0 && Math.Abs(tuned - _chC) < 0.02;
                bool onChD = _chD > 0 && Math.Abs(tuned - _chD) < 0.02;
                if (onChC) WriteDcsWingFreq(_chC);
                else if (onChD) WriteDcsWingFreq(_chD);
            }
            catch { }
        }

        private static void RememberManualDestByName(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return;
            // Ignore if the player explicitly switched back to their Home (Ch A) airfield
            if (!string.IsNullOrWhiteSpace(_crystalHomeName) &&
                string.Equals(name, _crystalHomeName, StringComparison.OrdinalIgnoreCase))
                return;
            IList fields = _progFieldsField?.GetValue(null) as IList;
            object af = FindFieldByName(fields, name);
            if (af != null) _manualDestAf = af;
        }

        private static void ClearPilotEmergencyState(object solo, bool clearPin)
        {
            if (solo == null) return;
            try
            {
                BindingFlags bf = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
                Type st = solo.GetType();
                var towers = new List<object>();
                object act = st.GetField("Active", bf)?.GetValue(solo);
                object pin = st.GetField("Pinned", bf)?.GetValue(solo);
                if (act != null) towers.Add(act);
                if (pin != null) towers.Add(pin);
                if (st.GetField("Towers", bf)?.GetValue(solo) is IDictionary twDict)
                {
                    foreach (object v in twDict.Values)
                        if (v != null) towers.Add(v);
                }
                foreach (object tw in towers)
                {
                    Type tt = tw.GetType();
                    FieldInfo fEmg = tt.GetField("<Emergency>k__BackingField", bf);
                    if (fEmg != null && fEmg.FieldType == typeof(bool)) fEmg.SetValue(tw, false);
                    FieldInfo fMay = tt.GetField("mayday", bf);
                    if (fMay != null && fMay.FieldType == typeof(bool)) fMay.SetValue(tw, false);
                }
                if (clearPin)
                {
                    st.GetField("Pinned", bf)?.SetValue(solo, null);
                    st.GetField("PinFreqs", bf)?.SetValue(solo, null);
                }
            }
            catch { }
        }

        private static object FindFieldByName(IList fields, string name)
        {
            if (fields == null || string.IsNullOrWhiteSpace(name) || _afNameField == null) return null;
            string trimmed = name.Trim();
            foreach (object af in fields)
            {
                if (af == null) continue;
                string n = _afNameField.GetValue(af) as string ?? "";
                if (string.Equals(n, trimmed, StringComparison.OrdinalIgnoreCase)) return af;
            }
            // Strip Allied ALG / RAF strip codes (e.g. "A7 Azeville" -> "Azeville", "B-14 Amblie" -> "Amblie")
            string stripped = Regex.Replace(trimmed, @"^[AB]\-?\d+\s+", "", RegexOptions.IgnoreCase).Trim();
            if (!string.Equals(stripped, trimmed, StringComparison.OrdinalIgnoreCase) && stripped.Length > 0)
            {
                foreach (object af in fields)
                {
                    if (af == null) continue;
                    string n = _afNameField.GetValue(af) as string ?? "";
                    if (string.Equals(n, stripped, StringComparison.OrdinalIgnoreCase)) return af;
                }
                return FindBestAirfieldFuzzy(fields, stripped);
            }
            return null;
        }

        private static object ResolveDestAirfield(IList fields, object homeAf)
        {
            if (fields == null || fields.Count == 0) return null;

            // Priority 1: Airfield manually selected by the player via Radial Wheel -> General -> Select Airfield
            // Remembered in _manualDestAf so switching back to Ch A (Home) for takeoff keeps Ch B locked on arrival!
            try
            {
                object solo = GetActivePilot();
                if (solo != null)
                {
                    BindingFlags bf = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
                    object pinnedTower = solo.GetType().GetField("Pinned", bf)?.GetValue(solo);
                    if (pinnedTower != null)
                    {
                        object pinnedAf = pinnedTower.GetType().GetField("F", bf)?.GetValue(pinnedTower);
                        if (pinnedAf != null && !ReferenceEquals(pinnedAf, homeAf))
                            _manualDestAf = pinnedAf;
                    }
                }
            }
            catch { }

            if (_manualDestAf != null) return _manualDestAf;

            // Priority 2: Mission flight plan Landing waypoint (if different from Home)
            if (!string.IsNullOrWhiteSpace(_crystalDestName) &&
                !string.Equals(_crystalDestName, _crystalHomeName, StringComparison.OrdinalIgnoreCase))
            {
                object byPlan = FindFieldByName(fields, _crystalDestName);
                if (byPlan != null) return byPlan;
            }

            // No auto-nearest jumping in dense Normandy airspace — stays clean until player picks via Select Airfield
            return null;
        }

        private static void ApplyCrystalFreqsToAirfield(object af, double[] crystalFreqs)
        {
            if (af == null || _afOwnField == null || _afVhfField == null) return;
            var own = _afOwnField.GetValue(af) as Dictionary<string, double[]>;
            if (own == null)
            {
                own = new Dictionary<string, double[]>(StringComparer.OrdinalIgnoreCase);
                _afOwnField.SetValue(af, own);
            }

            if (!_origAfOwn.ContainsKey(af))
            {
                var snap = new Dictionary<string, double[]>(StringComparer.OrdinalIgnoreCase);
                foreach (var kv in own) snap[kv.Key] = (double[])kv.Value.Clone();
                _origAfOwn[af] = snap;
            }

            if (!_origAfVhf.ContainsKey(af))
                _origAfVhf[af] = Convert.ToDouble(_afVhfField.GetValue(af));

            if (crystalFreqs.Length > 0 && crystalFreqs[0] > 0)
                _afVhfField.SetValue(af, crystalFreqs[0]);

            // Give the bound airfield EXCLUSIVELY its SCR-522 crystal(s) so leftover stock VHF freqs
            // (e.g. Biniville stock 118.0 vs Azeville Ch B 118.0) NEVER hijack another crystal!
            // RestoreAirfieldOwn() restores all original frequencies when unbinding or flying jets.
            foreach (string role in TowerRoles)
            {
                var list = new List<double>();
                foreach (double cf in crystalFreqs)
                {
                    if (cf > 0 && !list.Exists(x => Math.Abs(x - cf) < 0.001))
                        list.Add(cf);
                }
                if (list.Count > 0)
                    own[role] = list.ToArray();
            }
        }

        private static void RestoreAirfieldOwn(object af)
        {
            if (af == null || _afOwnField == null) return;
            if (_origAfOwn.TryGetValue(af, out var snap))
            {
                var restored = new Dictionary<string, double[]>(StringComparer.OrdinalIgnoreCase);
                foreach (var kv in snap) restored[kv.Key] = (double[])kv.Value.Clone();
                _afOwnField.SetValue(af, restored);
                _origAfOwn.Remove(af);
            }
            if (_afVhfField != null && _origAfVhf.TryGetValue(af, out double vhf))
            {
                _afVhfField.SetValue(af, vhf);
                _origAfVhf.Remove(af);
            }
        }

        private static readonly Dictionary<object, double> _origSectorFreq = new();

        private static bool HasCrystalGciFreq(double chC)
        {
            if (chC <= 0) return true;
            try
            {
                object cfg = _progCfgField?.GetValue(null);
                if (cfg != null)
                {
                    if (cfg.GetType().GetProperty("Frequencies")?.GetValue(cfg) is Dictionary<string, double> freqs)
                    {
                        if (!freqs.TryGetValue("AWACS", out double fAw) || Math.Abs(fAw - chC) > 0.001) return false;
                        if (!freqs.TryGetValue("Fighter Control", out double fFc) || Math.Abs(fFc - chC) > 0.001) return false;
                    }
                    if (_csType != null && cfg.GetType().GetProperty("CenterSectors")?.GetValue(cfg) is IList sectors)
                    {
                        if (!AllGciSectorsMatch(sectors, chC, requireAtLeastOne: true)) return false;
                    }
                }
                if (_twFreqsField?.GetValue(null) is Dictionary<string, double> twFreqs)
                {
                    if (twFreqs.TryGetValue("AWACS", out double fTwAw) && Math.Abs(fTwAw - chC) > 0.001) return false;
                }
                if (_csType != null && _twCenterSectorsField?.GetValue(null) is IList twSectors)
                {
                    if (!AllGciSectorsMatch(twSectors, chC, requireAtLeastOne: true)) return false;
                }
            }
            catch { }
            return true;
        }

        private static bool AllGciSectorsMatch(IList sectors, double chC, bool requireAtLeastOne)
        {
            if (sectors == null || _csType == null) return !requireAtLeastOne;
            PropertyInfo pName = _csType.GetProperty("Name");
            PropertyInfo pFreq = _csType.GetProperty("Freq");
            PropertyInfo pGci  = _csType.GetProperty("Gci");
            int found = 0;
            foreach (object sec in sectors)
            {
                if (sec == null) continue;
                string nm = pName?.GetValue(sec) as string ?? "";
                bool isGci = pGci != null && Convert.ToBoolean(pGci.GetValue(sec) ?? false);
                if (isGci || string.Equals(nm, "Fighter Control", StringComparison.OrdinalIgnoreCase))
                {
                    found++;
                    double f = Convert.ToDouble(pFreq?.GetValue(sec) ?? 0.0);
                    if (Math.Abs(f - chC) > 0.001) return false;
                }
            }
            return !requireAtLeastOne || found > 0;
        }

        private static void PatchGciSectorList(IList sectors, double chC)
        {
            if (sectors == null || _csType == null) return;
            PropertyInfo pName = _csType.GetProperty("Name");
            PropertyInfo pFreq = _csType.GetProperty("Freq");
            PropertyInfo pGci  = _csType.GetProperty("Gci");
            int updated = 0;

            foreach (object sec in sectors)
            {
                if (sec == null) continue;
                string nm = pName?.GetValue(sec) as string ?? "";
                bool isGci = pGci != null && Convert.ToBoolean(pGci.GetValue(sec) ?? false);
                if (isGci || string.Equals(nm, "Fighter Control", StringComparison.OrdinalIgnoreCase))
                {
                    if (!_origSectorFreq.ContainsKey(sec))
                        _origSectorFreq[sec] = Convert.ToDouble(pFreq?.GetValue(sec) ?? 130.0);
                    pFreq?.SetValue(sec, chC);
                    updated++;
                }
            }

            if (updated == 0)
            {
                var coords = new (double Lat, double Lon)[] { (50.1, 0.2), (14.5, 145.2) };
                foreach (var (lat, lon) in coords)
                {
                    object sec = Activator.CreateInstance(_csType);
                    pName?.SetValue(sec, "Fighter Control");
                    pFreq?.SetValue(sec, chC);
                    _csType.GetProperty("Lat")?.SetValue(sec, lat);
                    _csType.GetProperty("Lon")?.SetValue(sec, lon);
                    _csType.GetProperty("RadiusNm")?.SetValue(sec, 250.0);
                    _csType.GetProperty("Side")?.SetValue(sec, "");
                    pGci?.SetValue(sec, true);
                    sectors.Add(sec);
                }
            }
        }

        private static void ApplyCrystalGciFreq(double chC)
        {
            object cfg = _progCfgField?.GetValue(null);
            if (cfg != null)
            {
                // Update Cfg.Frequencies["AWACS"] & ["Fighter Control"]
                if (cfg.GetType().GetProperty("Frequencies")?.GetValue(cfg) is Dictionary<string, double> freqs)
                {
                    if (_origAwacsFreq == null && freqs.TryGetValue("AWACS", out double orig))
                        _origAwacsFreq = orig;
                    freqs["AWACS"] = chC;
                    freqs["Fighter Control"] = chC;
                }

                // Update Cfg.CenterSectors so GCI listens & replies on Channel C
                if (cfg.GetType().GetProperty("CenterSectors")?.GetValue(cfg) is IList sectors)
                    PatchGciSectorList(sectors, chC);
            }

            // CRITICAL: Also update live static Tower.Freqs & Tower.CenterSectors (which DCS-ATC rebuilds on Settings Save!)
            if (_twFreqsField?.GetValue(null) is Dictionary<string, double> twFreqs)
            {
                twFreqs["AWACS"] = chC;
                twFreqs["Fighter Control"] = chC;
            }
            if (_twCenterSectorsField?.GetValue(null) is IList twSectors)
                PatchGciSectorList(twSectors, chC);
        }

        private static DateTime _lastSrsSetFreqsUtc = DateTime.MinValue;

        private static void EnsureSrsListening(double chA, double chB, double chC, double chD = 0, bool force = false)
        {
            try
            {
                if (!force && (DateTime.UtcNow - _lastSrsSetFreqsUtc).TotalSeconds < 2.0) return;
                object srs = _progSrsField?.GetValue(null);
                if (srs == null) return;
                BindingFlags bf = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
                var cur = srs.GetType().GetField("freqsMHz", bf)?.GetValue(srs) as double[];
                var list = new List<double>();
                if (cur != null) list.AddRange(cur);
                bool added = false;
                foreach (double f in new[] { chA, chB, chC, chD })
                {
                    if (f > 0 && !list.Exists(x => Math.Abs(x - f) < 0.001))
                    {
                        list.Add(f);
                        added = true;
                    }
                }
                if (added || force)
                {
                    _lastSrsSetFreqsUtc = DateTime.UtcNow;
                    srs.GetType().GetMethod("SetFreqs", bf)?.Invoke(srs, new object[] { list });
                }
            }
            catch { }
        }

        private static void ClearCrystalBindings()
        {
            if (_boundHomeAf == null && _boundDestAf == null && _boundChC <= 0 && _conflictShiftedAfs.Count == 0) return;
            RestoreAirfieldOwn(_boundHomeAf);
            RestoreAirfieldOwn(_boundDestAf);
            foreach (object af in _conflictShiftedAfs)
                RestoreAirfieldOwn(af);
            _conflictShiftedAfs.Clear();
            _boundHomeAf = null;
            _boundDestAf = null;
            _manualDestAf = null;
            _boundChA = _boundChB = _boundChC = 0;
            if (_origAwacsFreq != null)
            {
                object cfg = _progCfgField?.GetValue(null);
                if (cfg?.GetType().GetProperty("Frequencies")?.GetValue(cfg) is Dictionary<string, double> freqs)
                    freqs["AWACS"] = _origAwacsFreq.Value;
                if (_twFreqsField?.GetValue(null) is Dictionary<string, double> twFreqs)
                    twFreqs["AWACS"] = _origAwacsFreq.Value;
            }
            if (_csType != null && _origSectorFreq.Count > 0)
            {
                PropertyInfo pFreq = _csType.GetProperty("Freq");
                foreach (var kv in _origSectorFreq)
                {
                    try { pFreq?.SetValue(kv.Key, kv.Value); } catch { }
                }
                _origSectorFreq.Clear();
            }
        }

        private static void LogCrystalSync(object homeAf, object destAf)
        {
            try
            {
                string hName = homeAf != null ? (_afNameField?.GetValue(homeAf) as string ?? "?") : "(none)";
                string dName = destAf != null ? (_afNameField?.GetValue(destAf) as string ?? "?") : "(select)";
                string log = Path.Combine(AppContext.BaseDirectory, "atc-log.txt");
                File.AppendAllText(log,
                    $"[Warbirds] Crystal-Sync: Ch A={_chA:F2} ({hName}) | Ch B={_chB:F2} ({dName}) | Ch C={_chC:F2} (Fighter Control)\r\n");
            }
            catch { }
        }

        // --------------------------------------------------------------------
        // Full-Map Radial Wheel Arrival Picker (General -> Set Arrival (Ch B))
        // + Fuzzy Voice Matcher ("Channel B Azeville", "Set arrival Funtington")
        // --------------------------------------------------------------------
        private static object MakeWheelItem(string lbl, string txt, Array subArr = null) =>
            _itemCtor.Invoke(new object[] { lbl, txt, subArr });

        private static Array ToItemArray(List<object> list)
        {
            Array arr = Array.CreateInstance(_itemType, list.Count);
            for (int i = 0; i < list.Count; i++) arr.SetValue(list[i], i);
            return arr;
        }

        private static string ShortRangeTag(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return "?";
            string s = name.Trim();
            int sep = s.IndexOfAny(new[] { ' ', '-' });
            string w = sep > 0 ? s.Substring(0, sep) : s;
            return w.Length > 5 ? w.Substring(0, 5) : w;
        }

        private static void SyncArrivalMenu(bool wwii)
        {
            try
            {
                if (!wwii || _generalIdx < 0 || _wwiiWheelAll == null || _itemCtor == null || _afNameField == null) return;
                IList fields = _progFieldsField?.GetValue(null) as IList;
                if (fields == null || fields.Count == 0) return;

                string firstNm = _afNameField.GetValue(fields[0]) as string ?? "";
                string lastNm  = _afNameField.GetValue(fields[fields.Count - 1]) as string ?? "";
                string sig = $"{fields.Count}|{firstNm}|{lastNm}";
                if (sig == _lastArrivalMenuSig) return;
                _lastArrivalMenuSig = sig;

                var names = new List<string>();
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (object af in fields)
                {
                    if (af == null) continue;
                    string n = (_afNameField.GetValue(af) as string ?? "").Trim();
                    if (n.Length > 0 && seen.Add(n)) names.Add(n);
                }
                if (names.Count == 0) return;
                names.Sort(StringComparer.OrdinalIgnoreCase);

                List<object> arrivalChildren = new();
                if (names.Count <= 10)
                {
                    // Small maps (e.g., Marianas WWII): all airfields fit on a single ring!
                    foreach (string n in names)
                        arrivalChildren.Add(MakeWheelItem(n, "WarbirdsDest: " + n));
                }
                else
                {
                    // Large maps (e.g., Normandy 90 fields): clean alphabetical buckets, max 8-9 per ring
                    var buckets = new (string Label, char From, char To)[]
                    {
                        ("A - B", 'A', 'B'),
                        ("C - D", 'C', 'D'),
                        ("E - G", 'E', 'G'),
                        ("H - L", 'H', 'L'),
                        ("M - P", 'M', 'P'),
                        ("R - S", 'R', 'S'),
                        ("T - Z", 'T', 'Z')
                    };

                    var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    foreach (var b in buckets)
                    {
                        var group = new List<string>();
                        foreach (string n in names)
                        {
                            char ch = char.ToUpperInvariant(n[0]);
                            if (ch >= b.From && ch <= b.To)
                            {
                                group.Add(n);
                                used.Add(n);
                            }
                        }
                        if (group.Count == 0) continue;

                        if (group.Count <= 9)
                        {
                            var leaves = new List<object>();
                            foreach (string n in group) leaves.Add(MakeWheelItem(n, "WarbirdsDest: " + n));
                            arrivalChildren.Add(MakeWheelItem(b.Label, null, ToItemArray(leaves)));
                        }
                        else
                        {
                            // Split large bucket into balanced sub-pages (max 9 airfields per ring)
                            int numPages = (group.Count + 8) / 9;
                            int pageSize = (group.Count + numPages - 1) / numPages;
                            var pages = new List<object>();
                            for (int start = 0; start < group.Count; start += pageSize)
                            {
                                int count = Math.Min(pageSize, group.Count - start);
                                var leaves = new List<object>();
                                for (int k = 0; k < count; k++)
                                {
                                    string fn = group[start + k];
                                    leaves.Add(MakeWheelItem(fn, "WarbirdsDest: " + fn));
                                }
                                string firstTag = ShortRangeTag(group[start]);
                                string lastTag  = ShortRangeTag(group[start + count - 1]);
                                string pageLbl  = count == 1 ? group[start] : $"{firstTag} - {lastTag}";
                                pages.Add(MakeWheelItem(pageLbl, null, ToItemArray(leaves)));
                            }
                            arrivalChildren.Add(MakeWheelItem(b.Label, null, ToItemArray(pages)));
                        }
                    }

                    // Any airfield starting with a digit/symbol
                    var other = new List<object>();
                    foreach (string n in names)
                    {
                        if (!used.Contains(n)) other.Add(MakeWheelItem(n, "WarbirdsDest: " + n));
                    }
                    if (other.Count > 0)
                        arrivalChildren.Add(MakeWheelItem("Other", null, ToItemArray(other)));
                }

                object arrivalMenu = MakeWheelItem("Set Arrival (Ch B)", null, ToItemArray(arrivalChildren));
                object crystalCard = MakeWheelItem("Show Radio Crystals", "WarbirdsAction: show_crystals");

                var genList = new List<object> { arrivalMenu, crystalCard };
                if (_baseGeneralSub != null)
                {
                    foreach (object child in _baseGeneralSub)
                    {
                        // Hide stock "Select Airfield" ("Platz wählen") — replaced by full-map "Set Arrival (Ch B)"
                        string cLbl = _itemLabelProp?.GetValue(child) as string ?? "";
                        if (string.Equals(cLbl, "Select Airfield", StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(cLbl, "Platz wählen", StringComparison.OrdinalIgnoreCase))
                            continue;
                        genList.Add(child);
                    }
                }

                _wwiiWheelAll.SetValue(MakeWheelItem("General", null, ToItemArray(genList)), _generalIdx);
                if (_wheelIsWwii && _wheelAllArray != null)
                {
                    Array.Copy(_wwiiWheelAll, _wheelAllArray, _wheelAllArray.Length);
                    _whTopField?.SetValue(null, Array.CreateInstance(_itemType, 0));
                }
            }
            catch { }
        }

        private static string NormalizeAfKey(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            s = Regex.Replace(s.ToLowerInvariant(), @"\bst\.?\s+", "saint ");
            s = Regex.Replace(s, @"\b(tower|airfield|field|strip|base|airport|control|please|over)\b", " ");
            s = Regex.Replace(s, @"[^a-z0-9]", "");
            return s;
        }

        private static int Levenshtein(string a, string b)
        {
            int n = a.Length, m = b.Length;
            if (n == 0) return m;
            if (m == 0) return n;
            int[] prev = new int[m + 1];
            int[] curr = new int[m + 1];
            for (int j = 0; j <= m; j++) prev[j] = j;
            for (int i = 1; i <= n; i++)
            {
                curr[0] = i;
                for (int j = 1; j <= m; j++)
                {
                    int cost = a[i - 1] == b[j - 1] ? 0 : 1;
                    curr[j] = Math.Min(Math.Min(curr[j - 1] + 1, prev[j] + 1), prev[j - 1] + cost);
                }
                var tmp = prev; prev = curr; curr = tmp;
            }
            return prev[m];
        }

        public static object FindBestAirfieldFuzzy(IList fields, string query)
        {
            if (fields == null || string.IsNullOrWhiteSpace(query) || _afNameField == null) return null;
            string qTrim = query.Trim();
            string qNorm = NormalizeAfKey(qTrim);
            if (qNorm.Length < 3) return null;

            object bestAf = null;
            double bestScore = 0.0;

            foreach (object af in fields)
            {
                if (af == null) continue;
                string name = (_afNameField.GetValue(af) as string ?? "").Trim();
                if (name.Length == 0) continue;

                if (string.Equals(name, qTrim, StringComparison.OrdinalIgnoreCase))
                    return af;

                string nNorm = NormalizeAfKey(name);
                if (nNorm == qNorm) return af;

                double score = 0.0;
                if (nNorm.StartsWith(qNorm) || qNorm.StartsWith(nNorm))
                {
                    score = 0.92;
                }
                else if (nNorm.Contains(qNorm) && qNorm.Length >= 4)
                {
                    score = 0.88;
                }
                else
                {
                    int distFull = Levenshtein(qNorm, nNorm);
                    double simFull = 1.0 - (double)distFull / Math.Max(qNorm.Length, nNorm.Length);
                    score = simFull;

                    // Also compare against first word (e.g. "Abbeville" vs "Abbeville Drucat")
                    int sp = name.IndexOfAny(new[] { ' ', '-' });
                    if (sp > 2)
                    {
                        string firstNorm = NormalizeAfKey(name.Substring(0, sp));
                        if (firstNorm.Length >= 3)
                        {
                            int distFirst = Levenshtein(qNorm, firstNorm);
                            double simFirst = 1.0 - (double)distFirst / Math.Max(qNorm.Length, firstNorm.Length);
                            if (simFirst > score) score = simFirst;
                        }
                    }
                }

                if (score > bestScore)
                {
                    bestScore = score;
                    bestAf = af;
                }
            }

            return bestScore >= 0.62 ? bestAf : null;
        }

        private static void WriteDcsBanner(string msg)
        {
            if (string.IsNullOrWhiteSpace(msg)) return;
            try
            {
                string tmpRoot = Path.GetTempPath();
                string dcsTmp = Path.Combine(tmpRoot, "DCS");
                if (Directory.Exists(dcsTmp))
                    File.WriteAllText(Path.Combine(dcsTmp, "DcsAtc-WarbirdsBanner.txt"), msg);
                string obTmp = Path.Combine(tmpRoot, "DCS.openbeta");
                if (Directory.Exists(obTmp))
                    File.WriteAllText(Path.Combine(obTmp, "DcsAtc-WarbirdsBanner.txt"), msg);
            }
            catch { }
        }

        private static string SpellHeading3(int deg)
        {
            if (deg <= 0 || deg > 360) deg = 360;
            string[] words = { "zero", "one", "two", "three", "four", "five", "six", "seven", "eight", "niner" };
            int d1 = (deg / 100) % 10;
            int d2 = (deg / 10) % 10;
            int d3 = deg % 10;
            return $"{words[d1]} {words[d2]} {words[d3]}";
        }

        private static void ShowRadioCrystalsBanner(bool speak, bool fromWheel = false)
        {
            string hName = _boundHomeAf != null ? (_afNameField?.GetValue(_boundHomeAf) as string ?? "Home") :
                           (!string.IsNullOrWhiteSpace(_crystalHomeName) ? _crystalHomeName : "Home");
            string dName = _boundDestAf != null ? (_afNameField?.GetValue(_boundDestAf) as string ?? "Not Set") :
                           (_manualDestAf != null ? (_afNameField?.GetValue(_manualDestAf) as string ?? "Not Set") : "Not Set");

            string banner = $"[SCR-522 CRYSTALS]  Ch A: {hName} ({_chA:F2})  |  Ch B: {dName} ({_chB:F2})  |  Ch C: Fighter Control ({_chC:F2})  |  Ch D: Flight ({_chD:F2})";
            WriteDcsBanner(banner);

            if (speak)
            {
                if (fromWheel) EnqueuePilotVoice("Ground", "Check radio crystals.");
                string dSpoken = dName == "Not Set" ? "not set" : $"{NormalizeStationName(dName)} Tower";
                string hKind = (_wcActive && _wcHomeCarrier) ? "Pri-Fly" : "Tower";
                EnqueueCrewVoice($"Radio crystals: Channel A {NormalizeStationName(hName)} {hKind}, Channel B {dSpoken}, Channel C Fighter Control, Channel D Flight.");
            }
        }

        private static DateTime _lastMaydayRedirectAt = DateTime.MinValue;
        private static object _emergencyLockedAf = null;

        private static bool TryGetPlayerPos(out double px, out double pz)
        {
            px = pz = 0;
            try
            {
                BindingFlags bf = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
                object tel = _progCurrentTelMethod?.Invoke(null, null);
                if (tel == null)
                {
                    object solo = GetActivePilot();
                    tel = solo?.GetType().GetField("Tel", bf)?.GetValue(solo);
                }
                if (tel == null) return false;
                object pxObj = tel.GetType().GetProperty("X", bf)?.GetValue(tel) ?? tel.GetType().GetField("X", bf)?.GetValue(tel);
                object pzObj = tel.GetType().GetProperty("Z", bf)?.GetValue(tel) ?? tel.GetType().GetField("Z", bf)?.GetValue(tel);
                if (pxObj != null && pzObj != null)
                {
                    px = Convert.ToDouble(pxObj);
                    pz = Convert.ToDouble(pzObj);
                    return true;
                }
            }
            catch { }
            return false;
        }

        private static double GetDistanceNmToAirfield(object af, double px, double pz)
        {
            if (af == null || _afXField == null || _afZField == null) return double.MaxValue;
            try
            {
                double ax = Convert.ToDouble(_afXField.GetValue(af));
                double az = Convert.ToDouble(_afZField.GetValue(af));
                double dx = ax - px;
                double dz = az - pz;
                return Math.Sqrt(dx * dx + dz * dz) / 1852.0;
            }
            catch { return double.MaxValue; }
        }

        private static int GetHeadingToAirfield(object af, double px, double pz)
        {
            if (af == null || _afXField == null || _afZField == null) return 360;
            try
            {
                double ax = Convert.ToDouble(_afXField.GetValue(af));
                double az = Convert.ToDouble(_afZField.GetValue(af));
                int hdg = (int)Math.Round((Math.Atan2(az - pz, ax - px) * 180.0 / Math.PI + 360.0) % 360.0);
                return hdg == 0 ? 360 : hdg;
            }
            catch { return 360; }
        }

        private static object FindNearestFriendlyAirfield(out double distNm, out int hdgDeg)
        {
            distNm = double.MaxValue;
            hdgDeg = 360;
            try
            {
                IList fields = _progFieldsField?.GetValue(null) as IList;
                if (fields == null || fields.Count == 0 || _afXField == null || _afZField == null) return null;
                if (!TryGetPlayerPos(out double px, out double pz)) return null;

                object bestOpenAf = null, bestAnyAf = null;
                double bestOpenDistM = double.MaxValue, bestAnyDistM = double.MaxValue;
                double bestOpenDx = 0, bestOpenDz = 0, bestAnyDx = 0, bestAnyDz = 0;

                foreach (object af in fields)
                {
                    if (af == null) continue;
                    string afName = (_afNameField?.GetValue(af) as string ?? "").Trim();
                    int side = _afSideField != null ? Convert.ToInt32(_afSideField.GetValue(af)) : 0;
                    if (_wcActive && afName.Length > 0 && _wcAirfieldSides.TryGetValue(afName, out int wcSide))
                        side = wcSide;
                    if (side != 0 && _crystalSide != 0 && side != _crystalSide) continue;
                    double ax = Convert.ToDouble(_afXField.GetValue(af));
                    double az = Convert.ToDouble(_afZField.GetValue(af));
                    double dx = ax - px;
                    double dz = az - pz;
                    double dist = Math.Sqrt(dx * dx + dz * dz);
                    if (dist < bestAnyDistM)
                    {
                        bestAnyDistM = dist; bestAnyAf = af; bestAnyDx = dx; bestAnyDz = dz;
                    }
                    bool closed = _wcActive && afName.Length > 0 && _wcClosedAirfields.Contains(afName);
                    if (!closed && dist < bestOpenDistM)
                    {
                        bestOpenDistM = dist; bestOpenAf = af; bestOpenDx = dx; bestOpenDz = dz;
                    }
                }

                object bestAf = bestOpenAf ?? bestAnyAf;
                double bestDistM = bestOpenAf != null ? bestOpenDistM : bestAnyDistM;
                double bestDx = bestOpenAf != null ? bestOpenDx : bestAnyDx;
                double bestDz = bestOpenAf != null ? bestOpenDz : bestAnyDz;

                if (bestAf != null)
                {
                    distNm = bestDistM / 1852.0;
                    hdgDeg = (int)Math.Round((Math.Atan2(bestDz, bestDx) * 180.0 / Math.PI + 360.0) % 360.0);
                    if (hdgDeg == 0) hdgDeg = 360;
                }
                return bestAf;
            }
            catch { return null; }
        }

        private static object GetSoloActiveAirfield(object solo)
        {
            if (solo == null) return null;
            try
            {
                BindingFlags bf = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
                object tw = solo.GetType().GetField("Active", bf)?.GetValue(solo)
                         ?? solo.GetType().GetField("Pinned", bf)?.GetValue(solo);
                return tw?.GetType().GetField("F", bf)?.GetValue(tw);
            }
            catch { return null; }
        }

        private static void PinPlayerToAirfield(object solo, object targetAf)
        {
            if (solo == null || targetAf == null || _progTowerForMethod == null) return;
            try
            {
                BindingFlags bf = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
                // Clear emergency flag on any previous distant Tower so it stops vectoring the pilot
                object prevAct = solo.GetType().GetField("Active", bf)?.GetValue(solo);
                object prevPin = solo.GetType().GetField("Pinned", bf)?.GetValue(solo);
                foreach (object oldTw in new[] { prevAct, prevPin })
                {
                    if (oldTw == null) continue;
                    object oldAf = oldTw.GetType().GetField("F", bf)?.GetValue(oldTw);
                    if (oldAf != null && !ReferenceEquals(oldAf, targetAf))
                    {
                        oldTw.GetType().GetField("<Emergency>k__BackingField", bf)?.SetValue(oldTw, false);
                        oldTw.GetType().GetField("mayday", bf)?.SetValue(oldTw, false);
                    }
                }

                object newTw = _progTowerForMethod.Invoke(null, new object[] { solo, targetAf });
                if (newTw != null)
                {
                    solo.GetType().GetField("Active", bf)?.SetValue(solo, newTw);
                    solo.GetType().GetField("Pinned", bf)?.SetValue(solo, newTw);
                    if (ReferenceEquals(targetAf, _boundHomeAf) && !IsPlayerOnChannelB(solo) && _chA > 0)
                        solo.GetType().GetField("PinFreqs", bf)?.SetValue(solo, new double[] { _chA });
                    else if (_chB > 0)
                        solo.GetType().GetField("PinFreqs", bf)?.SetValue(solo, new double[] { _chB });
                }
            }
            catch { }
        }

        private static bool IsPlayerOnChannelA(object solo)
        {
            if (_chA <= 0) return false;
            double[] freqs = GetPlayerActiveVhfFreqs(solo);
            foreach (double f in freqs)
                if (Math.Abs(f - _chA) < 0.02) return true;
            return false;
        }

        private static bool IsPlayerOnChannelB(object solo)
        {
            if (_chB <= 0) return false;
            double[] freqs = GetPlayerActiveVhfFreqs(solo);
            foreach (double f in freqs)
                if (Math.Abs(f - _chB) < 0.02) return true;
            return false;
        }

        private static void TriggerMaydayEmergencyRedirect(bool speakCrew = true, bool force = false)
        {
            if (!force && (DateTime.UtcNow - _lastMaydayRedirectAt).TotalSeconds < 25.0) return;

            try
            {
                object bestAf = FindNearestFriendlyAirfield(out double distNm, out int hdg);
                if (bestAf == null) return;

                object solo = GetActivePilot();
                // If pilot ALREADY locked an emergency field OR already checked in Inbound to their Channel B field
                // within 8 NM (and within 3 NM of nearest), keep that field locked so Mayday never yanks them off approach!
                if (!force && solo != null && TryGetPlayerPos(out double px, out double pz))
                {
                    object curAf = _emergencyLockedAf ?? _inboundCheckedAf ?? GetSoloActiveAirfield(solo);
                    if (curAf != null && !ReferenceEquals(curAf, bestAf))
                    {
                        double curNm = GetDistanceNmToAirfield(curAf, px, pz);
                        bool keepLockedEmg = _emergencyLockedAf != null && curNm <= 15.0;
                        bool keepInbound   = _inboundCheckedAf != null && curNm <= 8.0 && (curNm - distNm) <= 3.0;
                        bool keepActive    = curNm <= 6.5 && (curNm - distNm) <= 2.5;
                        if (keepLockedEmg || keepInbound || keepActive)
                        {
                            bestAf = curAf;
                            distNm = curNm;
                            hdg = GetHeadingToAirfield(curAf, px, pz);
                        }
                    }
                }

                _lastMaydayRedirectAt = DateTime.UtcNow;
                _emergencyLockedAf = bestAf;

                string afName = _afNameField?.GetValue(bestAf) as string ?? "nearest field";

                // Lock Channel B immediately to nearest friendly airfield & pin DCS-ATC to it
                _manualDestAf = bestAf;
                SyncCrystals(true);
                PinPlayerToAirfield(solo, bestAf);

                string banner = $"[MAYDAY]  Ch B locked to nearest field: {afName} ({distNm:F1} NM, HDG {hdg:D3}) — Switch to Channel B!";
                WriteDcsBanner(banner);

                if (speakCrew)
                {
                    int roundedNm = Math.Max(1, (int)Math.Round(distNm));
                    bool onB = IsPlayerOnChannelB(solo);
                    string carrierHint = "";
                    if (_wcActive && !string.IsNullOrWhiteSpace(_wcCarrierName) && TryGetPlayerPos(out double cpx, out double cpz))
                    {
                        double cdx = _wcCarrierX - cpx, cdz = _wcCarrierZ - cpz;
                        double carNm = Math.Sqrt(cdx * cdx + cdz * cdz) / 1852.0;
                        if (carNm < distNm && carNm < 80.0)
                        {
                            int carHdg = (int)Math.Round((Math.Atan2(cdz, cdx) * 180.0 / Math.PI + 360.0) % 360.0);
                            if (carHdg == 0) carHdg = 360;
                            carrierHint = $" {_wcCarrierName} is {Math.Max(1, (int)Math.Round(carNm))} miles heading {SpellHeading3(carHdg)},";
                        }
                    }
                    string cue = onB
                        ? $"Mayday copied.{carrierHint} Channel B locked to nearest open field, {afName}, {roundedNm} miles, heading {SpellHeading3(hdg)}, orange smoke deployed. Call {afName} Tower."
                        : $"Mayday copied.{carrierHint} Channel B locked to nearest open field, {afName}, {roundedNm} miles, heading {SpellHeading3(hdg)}, orange smoke deployed. Switch to Channel B.";
                    EnqueueCrewVoice(cue, highPriority: true);
                }

                try
                {
                    string log = Path.Combine(AppContext.BaseDirectory, "atc-log.txt");
                    File.AppendAllText(log, $"[Warbirds] {banner}\r\n");
                }
                catch { }
            }
            catch { }
        }

        private static bool SetChannelBArrival(string spokenOrExactName, bool announce, bool fromWheel = false)
        {
            if (string.IsNullOrWhiteSpace(spokenOrExactName)) return false;
            IList fields = _progFieldsField?.GetValue(null) as IList;
            object af = FindFieldByName(fields, spokenOrExactName) ?? FindBestAirfieldFuzzy(fields, spokenOrExactName);
            if (af == null) return false;

            string realName = _afNameField?.GetValue(af) as string ?? spokenOrExactName;
            _manualDestAf = af;
            SyncCrystals(true);
            if (_departedCalled && !IsOnGround())
            {
                object solo = GetActivePilot();
                if (solo != null) PinPlayerToAirfield(solo, af);
            }

            try
            {
                string log = Path.Combine(AppContext.BaseDirectory, "atc-log.txt");
                File.AppendAllText(log, $"[Warbirds] Channel B arrival locked -> {realName}\r\n");
            }
            catch { }

            if (announce)
            {
                string spokenAf = NormalizeStationName(realName);
                if (fromWheel) EnqueuePilotVoice("Ground", $"Set Channel B to {spokenAf}.");
                string rwyWarn = (_wcActive && _wcClosedAirfields.Contains(realName))
                    ? $" Caution, {spokenAf} runway is cratered from bombing."
                    : "";
                EnqueueCrewVoice($"Channel B crystal set to {spokenAf} Tower.{rwyWarn}");
            }
            return true;
        }

        private static bool? _lastAudioFlagState;

        private static void SyncAudioFlag(bool wwii)
        {
            if (_lastAudioFlagState == wwii) return;
            _lastAudioFlagState = wwii;
            try
            {
                string flagFile = Path.Combine(Path.GetTempPath(), "DcsAtc-WwiiAudio.flag");
                if (wwii) File.WriteAllText(flagFile, "1");
                else if (File.Exists(flagFile)) File.Delete(flagFile);
            }
            catch { }
        }

        private static bool IsOnGround()
        {
            try
            {
                BindingFlags bf = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
                object tel = _progCurrentTelMethod?.Invoke(null, null);
                if (tel == null)
                {
                    object solo = GetActivePilot();
                    tel = solo?.GetType().GetField("Tel", bf)?.GetValue(solo);
                }
                if (tel == null) return true;
                Type tt = tel.GetType();
                // Check OnGround / Wow / Grounded property or field, else fallback to Agl / Ias
                object og = tt.GetProperty("OnGround", bf)?.GetValue(tel) ?? tt.GetField("OnGround", bf)?.GetValue(tel);
                if (og is bool b) return b;
                object agl = tt.GetProperty("Agl", bf)?.GetValue(tel) ?? tt.GetField("Agl", bf)?.GetValue(tel)
                          ?? tt.GetProperty("AltAgl", bf)?.GetValue(tel) ?? tt.GetField("AltAgl", bf)?.GetValue(tel);
                object ias = tt.GetProperty("Ias", bf)?.GetValue(tel) ?? tt.GetField("Ias", bf)?.GetValue(tel);
                if (agl != null)
                {
                    double dAgl = Convert.ToDouble(agl);
                    // Wheels on the runway/taxiway always read ~0-5 ft AGL even when rolling out fast into a strong headwind!
                    if (dAgl < 12.0) return true;
                    if (ias != null)
                        return dAgl < 25.0 && Convert.ToDouble(ias) < 65.0;
                }
            }
            catch { }
            return true;
        }

        private static PropertyInfo _winFormsOpenFormsProp;
        private static PropertyInfo _wpfAppCurrentProp;
        private static MethodInfo _wpfLogicalChildrenMethod;
        private static Type _wpfVisibilityType;
        private static DateTime _lastWheelWrapCheckUtc = DateTime.MinValue;
        private static bool _wheelWrappedOnce = false;

        private static string ReadWpfText(object obj)
        {
            if (obj == null) return "";
            if (obj is string s) return s;
            Type t = obj.GetType();
            object v = t.GetProperty("Text")?.GetValue(obj)
                    ?? t.GetProperty("Content")?.GetValue(obj)
                    ?? t.GetProperty("Header")?.GetValue(obj);
            if (v is string vs) return vs;
            if (v != null && v != obj) return ReadWpfText(v);
            return "";
        }

        private static bool SetWpfCollapsed(object obj)
        {
            if (obj == null || _wpfVisibilityType == null) return false;
            try
            {
                PropertyInfo pVis = obj.GetType().GetProperty("Visibility");
                if (pVis != null && pVis.CanWrite)
                {
                    object collapsed = Enum.Parse(_wpfVisibilityType, "Collapsed");
                    object cur = pVis.GetValue(obj);
                    if (!Equals(cur, collapsed))
                        pVis.SetValue(obj, collapsed);
                    return true;
                }
            }
            catch { }
            return false;
        }

        private static bool HideWpfUpdateSection(object node, object parent = null)
        {
            if (node == null || _wpfLogicalChildrenMethod == null) return false;
            try
            {
                Type nt = node.GetType();
                string typeName = nt.Name;

                // 1. Direct GroupBox / Expander / Card titled "Update" / "Updates" / "Aktualisierung"
                if (typeName == "GroupBox" || typeName == "Expander")
                {
                    string hdr = ReadWpfText(nt.GetProperty("Header")?.GetValue(node)).Trim();
                    if (Regex.IsMatch(hdr, @"^(updates?|aktualisier\w*)$", RegexOptions.IgnoreCase))
                    {
                        SetWpfCollapsed(node);
                        return true;
                    }
                }

                // 2. Collect logical children to inspect section containers (Border / StackPanel / Grid)
                var kids = new List<object>();
                if (_wpfLogicalChildrenMethod.Invoke(null, new object[] { node }) is IEnumerable rawKids)
                {
                    foreach (object k in rawKids)
                        if (k != null) kids.Add(k);
                }

                // If a Border / StackPanel / Grid directly holds an "Update" heading + update controls, collapse the whole box!
                if (typeName == "Border" || typeName == "StackPanel" || typeName == "Grid" || typeName == "WrapPanel")
                {
                    bool hasUpdateHeading = false;
                    foreach (object k in kids)
                    {
                        string kn = k.GetType().Name;
                        if (kn == "TextBlock" || kn == "Label")
                        {
                            string kt = ReadWpfText(k).Trim();
                            if (Regex.IsMatch(kt, @"^(updates?|aktualisier\w*)$", RegexOptions.IgnoreCase))
                            {
                                hasUpdateHeading = true;
                                break;
                            }
                        }
                    }
                    if (hasUpdateHeading)
                    {
                        // If wrapped inside a styled card Border, collapse that outer card too
                        if (parent != null && parent.GetType().Name == "Border")
                            SetWpfCollapsed(parent);
                        else
                            SetWpfCollapsed(node);
                        return true;
                    }
                }

                // 3. Fallback: hide any direct "Check for updates" button or "Look for a new version at start" checkbox
                if (typeName == "Button" || typeName == "CheckBox")
                {
                    string txt = ReadWpfText(node).Trim();
                    if (Regex.IsMatch(txt, @"check\s+for\s+updates?|update\s+now|look\s+for\s+(?:a\s+)?new\s+version|new\s+version\s+at\s+start|aktualisier|nach\s+updates?", RegexOptions.IgnoreCase))
                    {
                        SetWpfCollapsed(node);
                        return true;
                    }
                }

                foreach (object k in kids)
                    HideWpfUpdateSection(k, node);
            }
            catch { }
            return false;
        }

        private static void PatchWpfSettingsWindows()
        {
            try
            {
                if (_wpfAppCurrentProp == null)
                {
                    foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
                    {
                        string an = a.GetName().Name ?? "";
                        if (string.Equals(an, "PresentationFramework", StringComparison.OrdinalIgnoreCase))
                        {
                            _wpfAppCurrentProp = a.GetType("System.Windows.Application")?.GetProperty("Current");
                            Type lth = a.GetType("System.Windows.LogicalTreeHelper");
                            if (lth != null)
                            {
                                foreach (MethodInfo mi in lth.GetMethods(BindingFlags.Public | BindingFlags.Static))
                                {
                                    if (mi.Name == "GetChildren" && mi.GetParameters().Length == 1 &&
                                        mi.GetParameters()[0].ParameterType.Name == "DependencyObject")
                                    {
                                        _wpfLogicalChildrenMethod = mi;
                                        break;
                                    }
                                }
                            }
                        }
                        else if (string.Equals(an, "PresentationCore", StringComparison.OrdinalIgnoreCase))
                        {
                            _wpfVisibilityType = a.GetType("System.Windows.Visibility");
                        }
                    }
                }
                object curApp = _wpfAppCurrentProp?.GetValue(null);
                if (curApp == null || _wpfLogicalChildrenMethod == null || _wpfVisibilityType == null) return;

                object disp = curApp.GetType().GetProperty("Dispatcher")?.GetValue(curApp);
                MethodInfo beginInv = disp?.GetType().GetMethod("BeginInvoke", new Type[] { typeof(Delegate), typeof(object[]) });
                MethodInfo beginInv1 = beginInv == null ? disp?.GetType().GetMethod("BeginInvoke", new Type[] { typeof(Action) }) : null;
                Action act = () =>
                {
                    try
                    {
                        if (curApp.GetType().GetProperty("Windows")?.GetValue(curApp) is IEnumerable wins)
                        {
                            foreach (object w in wins)
                                HideWpfUpdateSection(w, null);
                        }
                    }
                    catch { }
                };
                if (beginInv != null)
                    beginInv.Invoke(disp, new object[] { act, Array.Empty<object>() });
                else if (beginInv1 != null)
                    beginInv1.Invoke(disp, new object[] { act });
            }
            catch { }
        }

        private static Type _wfCtrlType;
        private static PropertyInfo _wfCtrlControlsProp;
        private static PropertyInfo _wfCtrlTextProp;
        private static PropertyInfo _wfCtrlVisibleProp;
        private static PropertyInfo _wfCtrlEnabledProp;

        private static readonly Regex UpdateControlTextRx = new(
            @"check\s+for\s+updates?|update\s+now|look\s+for\s+(?:a\s+)?new\s+version|new\s+version\s+at\s+start|nach\s+updates?|beim\s+start\s+nach\s+einer\s+neuen\s+version",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex UpdateHeaderTextRx = new(
            @"^(updates?|aktualisier\w*)$",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static bool HasCommandLineArg(string flag)
        {
            try
            {
                string[] args = Environment.GetCommandLineArgs();
                for (int i = 1; i < args.Length; i++)
                    if (string.Equals(args[i], flag, StringComparison.OrdinalIgnoreCase))
                        return true;
            }
            catch { }
            return false;
        }

        private static void EnsureWinFormsMetadata(object sampleCtrl = null)
        {
            if (_wfCtrlType != null && _wfCtrlControlsProp != null) return;
            Type ctrlType = null;
            if (sampleCtrl != null)
            {
                Type t = sampleCtrl.GetType();
                while (t != null)
                {
                    if (string.Equals(t.FullName, "System.Windows.Forms.Control", StringComparison.Ordinal))
                    {
                        ctrlType = t;
                        break;
                    }
                    t = t.BaseType;
                }
            }
            if (ctrlType == null)
            {
                foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
                {
                    if (!string.Equals(a.GetName().Name, "System.Windows.Forms", StringComparison.OrdinalIgnoreCase)) continue;
                    _winFormsOpenFormsProp ??= a.GetType("System.Windows.Forms.Application")?.GetProperty("OpenForms");
                    ctrlType = a.GetType("System.Windows.Forms.Control");
                    break;
                }
            }
            if (ctrlType != null)
            {
                _wfCtrlType = ctrlType;
                BindingFlags bf = BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly;
                _wfCtrlControlsProp = ctrlType.GetProperty("Controls", bf) ?? ctrlType.GetProperty("Controls");
                _wfCtrlTextProp     = ctrlType.GetProperty("Text", bf)     ?? ctrlType.GetProperty("Text");
                _wfCtrlVisibleProp  = ctrlType.GetProperty("Visible", bf)  ?? ctrlType.GetProperty("Visible");
                _wfCtrlEnabledProp  = ctrlType.GetProperty("Enabled", bf)  ?? ctrlType.GetProperty("Enabled");
            }
        }

        private static bool HasDirectUpdateControl(object container)
        {
            if (container == null || _wfCtrlTextProp == null || _wfCtrlControlsProp == null) return false;
            try
            {
                if (_wfCtrlControlsProp.GetValue(container) is IEnumerable kids)
                {
                    foreach (object k in kids)
                    {
                        if (k == null) continue;
                        string txt = (_wfCtrlTextProp.GetValue(k) as string ?? "").Trim();
                        if (UpdateControlTextRx.IsMatch(txt)) return true;
                    }
                }
            }
            catch { }
            return false;
        }

        private static void UncheckCheckBoxesRecursive(object ctrl)
        {
            if (ctrl == null || _wfCtrlControlsProp == null) return;
            try
            {
                PropertyInfo chkProp = ctrl.GetType().GetProperty("Checked", BindingFlags.Public | BindingFlags.Instance);
                if (chkProp != null && chkProp.CanWrite && chkProp.PropertyType == typeof(bool))
                    chkProp.SetValue(ctrl, false);

                if (_wfCtrlControlsProp.GetValue(ctrl) is IEnumerable kids)
                {
                    foreach (object k in kids)
                        UncheckCheckBoxesRecursive(k);
                }
            }
            catch { }
        }

        private static void BrandWarbirdsSettingsForm(object form)
        {
            if (form == null || _wfCtrlTextProp == null) return;
            try
            {
                string curTitle = _wfCtrlTextProp.GetValue(form) as string ?? "";
                if (curTitle.IndexOf("DCS-ATC", StringComparison.OrdinalIgnoreCase) >= 0 &&
                    curTitle.IndexOf("Warbirds", StringComparison.OrdinalIgnoreCase) < 0)
                {
                    _wfCtrlTextProp.SetValue(form, curTitle.Replace("DCS-ATC", "DCS-ATC Warbirds"));
                }

                string icoPath = Path.Combine(AppContext.BaseDirectory, "warbirds.ico");
                if (File.Exists(icoPath))
                {
                    PropertyInfo iconProp = form.GetType().GetProperty("Icon", BindingFlags.Public | BindingFlags.Instance);
                    if (iconProp != null && iconProp.CanWrite)
                    {
                        object iconObj = Activator.CreateInstance(iconProp.PropertyType, new object[] { icoPath });
                        if (iconObj != null) iconProp.SetValue(form, iconObj);
                    }
                }
            }
            catch { }
        }

        private static readonly HashSet<int> _customizedSettingsForms = new();

        private static readonly Regex WwiiRemoveSectionHeaderRx = new(
            @"^(updates?|aktualisier\w*|voice\s+per\s+station\s*\*?|stimme\s+pro\s+station\s*\*?)$",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex WwiiForceOffRowRx = new(
            @"check\s+for\s+updates?|update\s+now|look\s+for\s+(?:a\s+)?new\s+version|new\s+version\s+at\s+start|nach\s+updates?|beim\s+start\s+nach\s+einer\s+neuen\s+version|" +
            @"your\s+ai\s+wingmen\s+transmit|eigene\s+ki-?flügelmänner|" +
            @"atis\s+broadcast|atis-?sendung|" +
            @"random\s+notams|zufällige\s+notams|" +
            @"watch\s+airspace|luftraum\s+überwachen|" +
            @"awacs\s+picture\s+as\s+bullseye|awacs-?lage\s+als\s+bullseye|" +
            @"check\s+transponder|transponder\s+prüfen",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex WwiiRemoveRowKeepValRx = new(
            @"^altimeter\s+setting|^höhenmesser|" +
            @"tanker\s+guides\s+you|tanker\s+führt\s+dich",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static void RemoveControlSafe(object parent, object child)
        {
            if (parent == null || child == null || _wfCtrlType == null || _wfCtrlControlsProp == null) return;
            try
            {
                _wfCtrlVisibleProp?.SetValue(child, false);
                _wfCtrlEnabledProp?.SetValue(child, false);
                object rawCol = _wfCtrlControlsProp.GetValue(parent);
                MethodInfo rem = rawCol?.GetType().GetMethod("Remove", new Type[] { _wfCtrlType });
                rem?.Invoke(rawCol, new object[] { child });
            }
            catch { }
        }

        private static void SetCheckBoxesRecursive(object ctrl, bool state)
        {
            if (ctrl == null || _wfCtrlControlsProp == null) return;
            try
            {
                PropertyInfo chkProp = ctrl.GetType().GetProperty("Checked", BindingFlags.Public | BindingFlags.Instance);
                if (chkProp != null && chkProp.CanWrite && chkProp.PropertyType == typeof(bool))
                    chkProp.SetValue(ctrl, state);

                if (_wfCtrlControlsProp.GetValue(ctrl) is IEnumerable kids)
                {
                    foreach (object k in kids)
                        SetCheckBoxesRecursive(k, state);
                }
            }
            catch { }
        }

        private static void CompactAndFilterTable(object tbl)
        {
            if (tbl == null || _wfCtrlType == null || _wfCtrlTextProp == null || _wfCtrlControlsProp == null) return;
            if (!string.Equals(tbl.GetType().Name, "TableLayoutPanel", StringComparison.Ordinal)) return;
            try
            {
                MethodInfo getPos  = tbl.GetType().GetMethod("GetPositionFromControl", new Type[] { _wfCtrlType });
                MethodInfo setRow  = tbl.GetType().GetMethod("SetRow", new Type[] { _wfCtrlType, typeof(int) });
                MethodInfo setCol  = tbl.GetType().GetMethod("SetColumn", new Type[] { _wfCtrlType, typeof(int) });
                MethodInfo getSpan = tbl.GetType().GetMethod("GetColumnSpan", new Type[] { _wfCtrlType });
                if (getPos == null || setRow == null || setCol == null) return;

                // Ensure layout engine has assigned cell positions for auto-placed controls
                tbl.GetType().GetMethod("PerformLayout", Type.EmptyTypes)?.Invoke(tbl, null);

                var byRow = new SortedDictionary<int, List<(object ctrl, int col)>>();
                int fallbackRow = 0;
                int fallbackCol = 0;
                if (_wfCtrlControlsProp.GetValue(tbl) is IEnumerable kids)
                {
                    foreach (object k in kids)
                    {
                        if (k == null) continue;
                        object pos = getPos.Invoke(tbl, new object[] { k });
                        int r = pos != null ? Convert.ToInt32(pos.GetType().GetProperty("Row")?.GetValue(pos) ?? -1) : -1;
                        int c = pos != null ? Convert.ToInt32(pos.GetType().GetProperty("Column")?.GetValue(pos) ?? -1) : -1;
                        if (r < 0 || c < 0)
                        {
                            int span = getSpan != null ? Convert.ToInt32(getSpan.Invoke(tbl, new object[] { k })) : 1;
                            if (span >= 2 && fallbackCol > 0) { fallbackRow++; fallbackCol = 0; }
                            r = fallbackRow;
                            c = fallbackCol;
                            fallbackCol += Math.Max(1, span);
                            if (fallbackCol >= 2) { fallbackRow++; fallbackCol = 0; }
                        }
                        if (!byRow.TryGetValue(r, out var list))
                        {
                            list = new List<(object, int)>();
                            byRow[r] = list;
                        }
                        list.Add((k, c));
                    }
                }

                bool removedAny = false;
                var keptRows = new List<List<(object ctrl, int col)>>();
                foreach (var kv in byRow)
                {
                    bool removeRow = false;
                    bool forceOff = false;
                    foreach (var item in kv.Value)
                    {
                        string txt = (_wfCtrlTextProp.GetValue(item.ctrl) as string ?? "").Trim();
                        if (WwiiForceOffRowRx.IsMatch(txt))
                        {
                            removeRow = true;
                            forceOff = true;
                            break;
                        }
                        if (WwiiRemoveRowKeepValRx.IsMatch(txt))
                        {
                            removeRow = true;
                            break;
                        }
                    }

                    if (removeRow)
                    {
                        removedAny = true;
                        foreach (var item in kv.Value)
                        {
                            if (forceOff) SetCheckBoxesRecursive(item.ctrl, false);
                            RemoveControlSafe(tbl, item.ctrl);
                        }
                    }
                    else
                    {
                        keptRows.Add(kv.Value);
                    }
                }

                if (removedAny)
                {
                    for (int newR = 0; newR < keptRows.Count; newR++)
                    {
                        foreach (var item in keptRows[newR])
                        {
                            setRow.Invoke(tbl, new object[] { item.ctrl, newR });
                            setCol.Invoke(tbl, new object[] { item.ctrl, item.col });
                        }
                    }
                    PropertyInfo rcProp = tbl.GetType().GetProperty("RowCount", BindingFlags.Public | BindingFlags.Instance);
                    if (rcProp != null && rcProp.CanWrite)
                        rcProp.SetValue(tbl, keptRows.Count);
                    tbl.GetType().GetMethod("PerformLayout", Type.EmptyTypes)?.Invoke(tbl, null);
                }
            }
            catch { }
        }

        private static void CustomizeModulesTable(object tbl)
        {
            if (tbl == null || _wfCtrlType == null || _wfCtrlTextProp == null || _wfCtrlControlsProp == null) return;
            if (!string.Equals(tbl.GetType().Name, "TableLayoutPanel", StringComparison.Ordinal)) return;
            try
            {
                MethodInfo setRow = tbl.GetType().GetMethod("SetRow", new Type[] { _wfCtrlType, typeof(int) });
                MethodInfo setCol = tbl.GetType().GetMethod("SetColumn", new Type[] { _wfCtrlType, typeof(int) });
                if (setRow == null || setCol == null) return;

                var allKids = new List<object>();
                if (_wfCtrlControlsProp.GetValue(tbl) is IEnumerable kids)
                {
                    foreach (object k in kids)
                        if (k != null) allKids.Add(k);
                }

                object masterChk = null;
                object aiRadioChk = null;
                object carrierChk = null;
                object footerLbl = null;

                foreach (object c in allKids)
                {
                    string txt = (_wfCtrlTextProp.GetValue(c) as string ?? "").Trim();
                    string typeName = c.GetType().Name;

                    if (Regex.IsMatch(txt, @"^DCS-ATC\s+(active|aktiv)", RegexOptions.IgnoreCase))
                    {
                        masterChk = c;
                    }
                    else if (Regex.IsMatch(txt, @"^(AI\s+radio|KI-?Funk)$", RegexOptions.IgnoreCase))
                    {
                        aiRadioChk = c;
                    }
                    else if (Regex.IsMatch(txt, @"^(Carrier|Träger)$", RegexOptions.IgnoreCase))
                    {
                        carrierChk = c;
                    }
                    else if (string.Equals(typeName, "Label", StringComparison.Ordinal) && txt.Length > 20)
                    {
                        footerLbl = c;
                    }
                    else
                    {
                        // Core Warbirds modules stay locked ON so nobody can accidentally disable Tower / Fighter Control / Crew Chief
                        if (Regex.IsMatch(txt, @"^(Air\s+traffic\s+control|Flugsicherung|AWACS|Ground\s+crew|Boden\w*)$", RegexOptions.IgnoreCase))
                            SetCheckBoxesRecursive(c, true);

                        RemoveControlSafe(tbl, c);
                    }
                }

                int nextRow = 0;
                if (masterChk != null)
                {
                    setRow.Invoke(tbl, new object[] { masterChk, nextRow });
                    setCol.Invoke(tbl, new object[] { masterChk, 0 });
                    nextRow++;
                }
                if (aiRadioChk != null || carrierChk != null)
                {
                    int col = 0;
                    if (aiRadioChk != null)
                    {
                        setRow.Invoke(tbl, new object[] { aiRadioChk, nextRow });
                        setCol.Invoke(tbl, new object[] { aiRadioChk, col++ });
                    }
                    if (carrierChk != null)
                    {
                        setRow.Invoke(tbl, new object[] { carrierChk, nextRow });
                        setCol.Invoke(tbl, new object[] { carrierChk, col });
                    }
                    nextRow++;
                }
                if (footerLbl != null)
                {
                    setRow.Invoke(tbl, new object[] { footerLbl, nextRow });
                    setCol.Invoke(tbl, new object[] { footerLbl, 0 });
                    nextRow++;
                }

                PropertyInfo rcProp = tbl.GetType().GetProperty("RowCount", BindingFlags.Public | BindingFlags.Instance);
                if (rcProp != null && rcProp.CanWrite)
                    rcProp.SetValue(tbl, nextRow);
                tbl.GetType().GetMethod("PerformLayout", Type.EmptyTypes)?.Invoke(tbl, null);
            }
            catch { }
        }

        private static void RelabelFighterControlControls(object ctrl)
        {
            if (ctrl == null || _wfCtrlTextProp == null || _wfCtrlControlsProp == null) return;
            try
            {
                string txt = (_wfCtrlTextProp.GetValue(ctrl) as string ?? "").Trim();
                if (string.Equals(txt, "AWACS", StringComparison.OrdinalIgnoreCase))
                    _wfCtrlTextProp.SetValue(ctrl, "Fighter Control");
                else if (Regex.IsMatch(txt, @"^AWACS\s+calls\s+new\s+groups\s+within$", RegexOptions.IgnoreCase))
                    _wfCtrlTextProp.SetValue(ctrl, "Fighter Control calls bogeys within");
                else if (Regex.IsMatch(txt, @"^AWACS\s+meldet\s+neue\s+Gruppen\s+innerhalb$", RegexOptions.IgnoreCase))
                    _wfCtrlTextProp.SetValue(ctrl, "Fighter Control meldet Ziele innerhalb");
                else if (Regex.IsMatch(txt, @"AI\s+fighters\s+fly\s+the\s+AWACS\s+assignment", RegexOptions.IgnoreCase))
                    _wfCtrlTextProp.SetValue(ctrl, "AI fighters fly Fighter Control intercepts (off: radio only)");
                else if (Regex.IsMatch(txt, @"KI-?Jäger\s+fliegen\s+den\s+AWACS-?Auftrag", RegexOptions.IgnoreCase))
                    _wfCtrlTextProp.SetValue(ctrl, "KI-Jäger fliegen Fighter-Control-Abfangeinsätze (aus: nur Funk)");

                if (_wfCtrlControlsProp.GetValue(ctrl) is IEnumerable kids)
                {
                    foreach (object k in kids)
                        RelabelFighterControlControls(k);
                }
            }
            catch { }
        }

        private static void StripSettingsUpdateSection(object container)
        {
            if (container == null || _wfCtrlType == null || _wfCtrlTextProp == null || _wfCtrlControlsProp == null) return;
            try
            {
                int key = System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(container);
                if (_customizedSettingsForms.Contains(key)) return;
                _customizedSettingsForms.Add(key);

                // Walk top-level panels of Settings Form:
                //   - Sidebar FlowLayoutPanel: remove "Frequencies" tab button, rename "AWACS" -> "Fighter Control"
                //   - Pages Panel: clean each FlowLayoutPanel page surgically
                if (_wfCtrlControlsProp.GetValue(container) is not IEnumerable topKids) return;
                foreach (object topChild in topKids)
                {
                    if (topChild == null) continue;
                    string topType = topChild.GetType().Name;

                    // Sidebar (FlowLayoutPanel docked Left containing Tab buttons)
                    if (string.Equals(topType, "FlowLayoutPanel", StringComparison.Ordinal))
                    {
                        var navItems = new List<object>();
                        if (_wfCtrlControlsProp.GetValue(topChild) is IEnumerable rawNav)
                            foreach (object n in rawNav) if (n != null) navItems.Add(n);

                        foreach (object nav in navItems)
                        {
                            string nTxt = (_wfCtrlTextProp.GetValue(nav) as string ?? "").Trim();
                            if (Regex.IsMatch(nTxt, @"^(Frequencies|Frequenzen)$", RegexOptions.IgnoreCase))
                                RemoveControlSafe(topChild, nav);
                            else if (string.Equals(nTxt, "AWACS", StringComparison.OrdinalIgnoreCase))
                                _wfCtrlTextProp.SetValue(nav, "Fighter Control");
                        }
                        continue;
                    }

                    // Pages host Panel (contains one FlowLayoutPanel per tab)
                    if (!string.Equals(topType, "Panel", StringComparison.Ordinal)) continue;
                    if (_wfCtrlControlsProp.GetValue(topChild) is not IEnumerable rawPages) continue;
                    foreach (object page in rawPages)
                    {
                        if (page == null || !string.Equals(page.GetType().Name, "FlowLayoutPanel", StringComparison.Ordinal)) continue;
                        var pKids = new List<object>();
                        if (_wfCtrlControlsProp.GetValue(page) is IEnumerable rawPKids)
                            foreach (object pk in rawPKids) if (pk != null) pKids.Add(pk);
                        if (pKids.Count == 0) continue;

                        string pageTitle = (_wfCtrlTextProp.GetValue(pKids[0]) as string ?? "").Trim();

                        // 1. Frequencies page: empty its controls (without disposing) so search can never surface modern UHF freqs
                        if (Regex.IsMatch(pageTitle, @"^(Frequencies|Frequenzen)$", RegexOptions.IgnoreCase))
                        {
                            foreach (object pk in pKids) RemoveControlSafe(page, pk);
                            continue;
                        }

                        // 2. Remove whole banned sections (UPDATE in General, VOICE PER STATION in Voices)
                        var removedSet = new HashSet<object>();
                        for (int i = 0; i < pKids.Count; i++)
                        {
                            string txt = (_wfCtrlTextProp.GetValue(pKids[i]) as string ?? "").Trim();
                            if (WwiiRemoveSectionHeaderRx.IsMatch(txt))
                            {
                                removedSet.Add(pKids[i]);
                                if (i + 1 < pKids.Count)
                                {
                                    if (HasDirectUpdateControl(pKids[i + 1]))
                                        SetCheckBoxesRecursive(pKids[i + 1], false);
                                    removedSet.Add(pKids[i + 1]);
                                }
                            }
                            else if (HasDirectUpdateControl(pKids[i]))
                            {
                                SetCheckBoxesRecursive(pKids[i], false);
                                removedSet.Add(pKids[i]);
                                if (i > 0)
                                {
                                    string prevTxt = (_wfCtrlTextProp.GetValue(pKids[i - 1]) as string ?? "").Trim();
                                    if (UpdateHeaderTextRx.IsMatch(prevTxt))
                                        removedSet.Add(pKids[i - 1]);
                                }
                            }
                        }
                        foreach (object rem in removedSet)
                            RemoveControlSafe(page, rem);

                        // 3. Modules page: lock core Warbirds modules ON, remove modern-only modules, compact WWII toggles
                        if (Regex.IsMatch(pageTitle, @"^(Modules|Module)$", RegexOptions.IgnoreCase))
                        {
                            foreach (object pk in pKids)
                                if (!removedSet.Contains(pk))
                                    CustomizeModulesTable(pk);
                            continue;
                        }

                        // 4. Filter & compact individual modern/conflicting rows in remaining TableLayoutPanels
                        foreach (object pk in pKids)
                            if (!removedSet.Contains(pk))
                                CompactAndFilterTable(pk);

                        // 5. AWACS page -> Fighter Control terminology
                        if (string.Equals(pageTitle, "AWACS", StringComparison.OrdinalIgnoreCase))
                            RelabelFighterControlControls(page);
                    }
                }
            }
            catch { }
        }

        private static bool TryRunWarbirdsSettings()
        {
            try
            {
                BindingFlags allStatic = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
                Type uiType  = _dcsAsm?.GetType("DcsAtc.Ui");
                Type setType = _dcsAsm?.GetType("DcsAtc.Settings");
                MethodInfo loadCfg   = _progType?.GetMethod("LoadConfig", allStatic);
                MethodInfo freeCon   = setType?.GetMethod("FreeConsole", allStatic);
                MethodInfo staMethod = setType?.GetMethod("Sta", allStatic);
                MethodInfo buildForm = setType?.GetMethod("Build", allStatic);
                if (_progCfgField == null || loadCfg == null || staMethod == null || buildForm == null)
                    return false;

                try
                {
                    FieldInfo enField = uiType?.GetField("En", allStatic);
                    if (enField != null)
                    {
                        string langFile = Path.Combine(AppContext.BaseDirectory, "lang.txt");
                        bool isEn = File.Exists(langFile) &&
                                    string.Equals(File.ReadAllText(langFile).Trim(), "en", StringComparison.OrdinalIgnoreCase);
                        enField.SetValue(null, isEn);
                    }
                }
                catch { }

                loadCfg.Invoke(null, null);
                object cfg = _progCfgField.GetValue(null);
                if (cfg == null) return false;

                try { freeCon?.Invoke(null, null); } catch { }

                bool ran = false;
                Action staBody = () =>
                {
                    object form = buildForm.Invoke(null, new object[] { cfg, true });
                    if (form == null) return;
                    try
                    {
                        EnsureWinFormsMetadata(form);
                        StripSettingsUpdateSection(form);
                        BrandWarbirdsSettingsForm(form);

                        Type formBase = form.GetType();
                        while (formBase != null && !string.Equals(formBase.FullName, "System.Windows.Forms.Form", StringComparison.Ordinal))
                            formBase = formBase.BaseType;
                        if (formBase == null) return;

                        Type appType = formBase.Assembly.GetType("System.Windows.Forms.Application");
                        MethodInfo runMethod = appType?.GetMethod("Run", BindingFlags.Public | BindingFlags.Static, null, new Type[] { formBase }, null);
                        if (runMethod != null)
                        {
                            ran = true;
                            runMethod.Invoke(null, new object[] { form });
                        }
                    }
                    finally
                    {
                        if (form is IDisposable disp)
                            try { disp.Dispose(); } catch { }
                    }
                };

                staMethod.Invoke(null, new object[] { staBody });
                return ran;
            }
            catch
            {
                return false;
            }
        }

        private static void WrapWheelSend()
        {
            // Re-check open forms/windows every 1s so Settings dialogs are patched immediately without overhead
            if (_wheelWrappedOnce && (DateTime.UtcNow - _lastWheelWrapCheckUtc).TotalSeconds < 1.0) return;
            _lastWheelWrapCheckUtc = DateTime.UtcNow;
            try
            {
                PatchWpfSettingsWindows();
                EnsureWinFormsMetadata();

                Type ctrlType = _wfCtrlType;

                var foundForms = new List<object>();
                if (_winFormsOpenFormsProp?.GetValue(null) is IEnumerable forms)
                {
                    foreach (object f in forms)
                        if (f != null && !foundForms.Contains(f)) foundForms.Add(f);
                }
                try
                {
                    IntPtr mainHwnd = Process.GetCurrentProcess().MainWindowHandle;
                    if (mainHwnd != IntPtr.Zero && ctrlType != null)
                    {
                        object mainCtrl = ctrlType.GetMethod("FromHandle", BindingFlags.Public | BindingFlags.Static)?.Invoke(null, new object[] { mainHwnd });
                        if (mainCtrl != null && !foundForms.Contains(mainCtrl)) foundForms.Add(mainCtrl);
                    }
                }
                catch { }

                foreach (object f in foundForms)
                {
                    if (f == null) continue;
                    if (_whType == null || f.GetType() != _whType)
                    {
                        bool handleReady = Convert.ToBoolean(f.GetType().GetProperty("IsHandleCreated")?.GetValue(f) ?? false);
                        if (handleReady)
                        {
                            MethodInfo beginInv = f.GetType().GetMethod("BeginInvoke", new Type[] { typeof(Action) })
                                               ?? f.GetType().GetMethod("BeginInvoke", new Type[] { typeof(Delegate) });
                            Action act = () => { StripSettingsUpdateSection(f); BrandWarbirdsSettingsForm(f); };
                            if (beginInv != null) beginInv.Invoke(f, new object[] { act });
                            else act();
                        }
                    }
                    if (_whSendField != null && _whType != null && f.GetType() == _whType)
                    {
                        _wheelWrappedOnce = true;
                        if (_whSendField.GetValue(f) is Action<string> curSend && curSend.Method.DeclaringType != typeof(WarbirdsRuntime))
                            {
                                var origSend = curSend;
                                Action<string> wrappedSend = (string text) =>
                                {
                                    if (!string.IsNullOrEmpty(text))
                                    {
                                        if (text.StartsWith("switch ", StringComparison.OrdinalIgnoreCase))
                                            RememberManualDestByName(text.Substring(7).Trim());
                                        else if (text.IndexOf("cancel emergency", StringComparison.OrdinalIgnoreCase) >= 0)
                                        {
                                            _emergencyLockedAf = null;
                                            ClearPilotEmergencyState(GetActivePilot(), clearPin: false);
                                        }
                                        else if (text.IndexOf("going around", StringComparison.OrdinalIgnoreCase) >= 0)
                                        {
                                            _landingClearedAtUtc = DateTime.MinValue;
                                            _shortFinalFlareAf = null;
                                            _shortFinalFlareFired = false;
                                        }
                                        else if (text.IndexOf("mayday", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                                 text.IndexOf("pan pan", StringComparison.OrdinalIgnoreCase) >= 0)
                                            TriggerMaydayEmergencyRedirect(speakCrew: false);
                                    }
                                    if (DispatchWarbirdsCommand(text)) return;
                                    origSend(text);
                                };
                                _whSendField.SetValue(f, wrappedSend);
                            }

                            // Wrap Wheel.suggest (center-circle prompt) so modern phrases ("base, gear down, full stop") NEVER show in 1944 WWII mode!
                            // NOTE: Wheel.Suggested() sends $"{Item1}: {Item2}" (Role: Phrase), so Item1 MUST be a valid Role ("Tower"/"Ground"/"AWACS")!
                            if (_whSuggestField?.GetValue(f) is Func<ValueTuple<string, string>?> curSug && curSug.Method.DeclaringType != typeof(WarbirdsRuntime))
                            {
                                var origSug = curSug;
                                Func<ValueTuple<string, string>?> wrappedSug = () =>
                                {
                                    if (!IsWwii()) return origSug();
                                    try
                                    {
                                        object solo = GetActivePilot();
                                        string phase = GetSoloActivePhaseName(solo);
                                        bool onGround = IsOnGround();

                                        // Only suggest "clear of runway, taxi to parking" after actually being cleared to land & rolling out!
                                        if (onGround && IsLandingOrRollout())
                                            return ("Tower", "clear of runway, taxi to parking");

                                        if (!onGround && !_departedCalled &&
                                            (string.Equals(phase, "ClearedTakeoff", StringComparison.OrdinalIgnoreCase) ||
                                             string.Equals(phase, "Departing", StringComparison.OrdinalIgnoreCase)) &&
                                            !IsLandingOrRollout())
                                            return ("Tower", "clear of traffic");

                                        if (!onGround && _inboundCheckedAf != null &&
                                            (DateTime.UtcNow - _inboundCheckedAtUtc).TotalMinutes < 10.0 &&
                                            !IsLandingOrRollout())
                                            return ("Tower", "request permission to land");

                                        if (!onGround && (_departedCalled || string.Equals(phase, "Away", StringComparison.OrdinalIgnoreCase)) &&
                                            !IsLandingOrRollout() && (_boundDestAf != null || _manualDestAf != null) && IsPlayerOnChannelB(solo))
                                            return ("Tower", "inbound");

                                        var raw = origSug();
                                        if (!raw.HasValue) return null;
                                        string sRole = raw.Value.Item1 ?? "";
                                        string sPhrase = raw.Value.Item2 ?? "";
                                        string fullCmd = $"{sRole}: {sPhrase}";
                                        if (HiddenInWwii.Contains(fullCmd) ||
                                            Regex.IsMatch(sPhrase, @"\b(gear\s+down|base|final|initial|overhead|leaving|ifr|squawk|c\s*r\s*p|airspeed|knots|kts|flight\s+following|cancel\s+approach|touch\s+and\s+go|closed\s+pattern|wheels)\b", RegexOptions.IgnoreCase))
                                            return null;
                                        // Never suggest "runway vacated" before takeoff (e.g. when spawning directly on the runway at HoldShort)
                                        if (sPhrase.IndexOf("vacated", StringComparison.OrdinalIgnoreCase) >= 0 && !IsLandingOrRollout())
                                            return null;

                                        return (sRole, sPhrase);
                                    }
                                    catch { return null; }
                                };
                                _whSuggestField.SetValue(f, wrappedSug);
                            }
                        }
                    }
            }
            catch { }
        }

        private static string GetSoloActivePhaseName(object solo)
        {
            if (solo == null) return "";
            try
            {
                BindingFlags bf = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
                object tw = solo.GetType().GetField("Active", bf)?.GetValue(solo);
                if (tw == null) return "";
                object ph = tw.GetType().GetProperty("Phase", bf)?.GetValue(tw) ?? tw.GetType().GetField("phase", bf)?.GetValue(tw);
                return ph?.ToString() ?? "";
            }
            catch { return ""; }
        }

        private static DateTime _lastDispatchAt = DateTime.MinValue;

        public static bool DispatchWarbirdsCommand(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            try
            {
                if (text.StartsWith("WarbirdsCrew:", StringComparison.OrdinalIgnoreCase))
                {
                    if ((DateTime.UtcNow - _lastDispatchAt).TotalSeconds < 1.0) return true;
                    _lastDispatchAt = DateTime.UtcNow;
                    string action = text.Substring("WarbirdsCrew:".Length).Trim().ToLowerInvariant();
                    ExecuteCrewAction(action, fromWheel: true);
                    return true;
                }
                if (text.StartsWith("WarbirdsFlight:", StringComparison.OrdinalIgnoreCase))
                {
                    if ((DateTime.UtcNow - _lastDispatchAt).TotalSeconds < 1.0) return true;
                    _lastDispatchAt = DateTime.UtcNow;
                    string payload = text.Substring("WarbirdsFlight:".Length).Trim();
                    ExecuteWingPayload(payload);
                    return true;
                }
                if (text.StartsWith("WarbirdsDest:", StringComparison.OrdinalIgnoreCase))
                {
                    if ((DateTime.UtcNow - _lastDispatchAt).TotalSeconds < 0.5) return true;
                    _lastDispatchAt = DateTime.UtcNow;
                    string afName = text.Substring("WarbirdsDest:".Length).Trim();
                    SetChannelBArrival(afName, announce: true, fromWheel: true);
                    return true;
                }
                if (text.StartsWith("WarbirdsAir:", StringComparison.OrdinalIgnoreCase))
                {
                    if ((DateTime.UtcNow - _lastDispatchAt).TotalSeconds < 0.8) return true;
                    _lastDispatchAt = DateTime.UtcNow;
                    string act = text.Substring("WarbirdsAir:".Length).Trim().ToLowerInvariant();
                    if (act == "runway_clear") HandleAirborneRunwayClear(fromWheel: true);
                    else if (act == "inbound") HandleInboundCheckIn(null, fromWheel: true);
                    else if (act == "request_landing") HandleRequestPermissionToLand(null, fromWheel: true);
                    return true;
                }
                if (text.StartsWith("WarbirdsGci:", StringComparison.OrdinalIgnoreCase))
                {
                    if ((DateTime.UtcNow - _lastDispatchAt).TotalSeconds < 0.8) return true;
                    _lastDispatchAt = DateTime.UtcNow;
                    string act = text.Substring("WarbirdsGci:".Length).Trim().ToLowerInvariant();
                    if (act == "ground_report") HandleGroundTargetReport(fromWheel: true);
                    else if (act == "target_smoke") HandleRequestTargetSmoke(fromWheel: true);
                    else if (act == "target_flare") HandleRequestTargetFlare(fromWheel: true);
                    else if (act == "arrival_flare") HandleRequestArrivalFlare(null, fromWheel: true);
                    else if (act == "vector_home") HandleRequestVectorHome(fromWheel: true);
                    else if (act == "clear_comms") HandleToggleClearComms(fromWheel: true);
                    return true;
                }
                if (text.StartsWith("WarbirdsAction:", StringComparison.OrdinalIgnoreCase))
                {
                    if ((DateTime.UtcNow - _lastDispatchAt).TotalSeconds < 0.8) return true;
                    _lastDispatchAt = DateTime.UtcNow;
                    string act = text.Substring("WarbirdsAction:".Length).Trim().ToLowerInvariant();
                    if (act == "show_crystals") ShowRadioCrystalsBanner(speak: true, fromWheel: true);
                    else if (act == "clear_comms") HandleToggleClearComms(fromWheel: true);
                    return true;
                }
                // Center-circle Wheel.Suggested() dispatches ("Tower: clear of traffic", "Tower: inbound", etc.)
                if (text.Equals("Tower: clear of traffic", StringComparison.OrdinalIgnoreCase))
                {
                    if ((DateTime.UtcNow - _lastDispatchAt).TotalSeconds < 0.8) return true;
                    _lastDispatchAt = DateTime.UtcNow;
                    HandleAirborneRunwayClear(fromWheel: true);
                    return true;
                }
                if (text.Equals("Tower: inbound", StringComparison.OrdinalIgnoreCase))
                {
                    if ((DateTime.UtcNow - _lastDispatchAt).TotalSeconds < 0.8) return true;
                    _lastDispatchAt = DateTime.UtcNow;
                    HandleInboundCheckIn(null, fromWheel: true);
                    return true;
                }
                if (text.Equals("Tower: request permission to land", StringComparison.OrdinalIgnoreCase))
                {
                    if ((DateTime.UtcNow - _lastDispatchAt).TotalSeconds < 0.8) return true;
                    _lastDispatchAt = DateTime.UtcNow;
                    HandleRequestPermissionToLand(null, fromWheel: true);
                    return true;
                }
                if (text.Equals("Tower: clear of runway, taxi to parking", StringComparison.OrdinalIgnoreCase))
                {
                    if ((DateTime.UtcNow - _lastDispatchAt).TotalSeconds < 0.8) return true;
                    _lastDispatchAt = DateTime.UtcNow;
                    HandleGroundRunwayClear(fromWheel: true);
                    return true;
                }
            }
            catch { }
            return false;
        }

        private static void ExecuteCrewAction(string action, bool fromWheel = false)
        {
            _ = fromWheel;
            // Dispatch silently to DCS so only DCS's native Crew Chief & pilot voices play (zero double-talk!)
            string tmp = Path.GetTempPath();
            string crewFile = Path.Combine(tmp, "DcsAtc-WarbirdsCrew.txt");
            File.WriteAllText(crewFile, action);
        }

        private static DateTime _lastStockWingAtUtc = DateTime.MinValue;

        private static void ExecuteWingPayload(string payload)
        {
            if ((DateTime.UtcNow - _lastStockWingAtUtc).TotalSeconds > 1.5)
            {
                string tmp = Path.GetTempPath();
                string wingFile = Path.Combine(tmp, "DcsAtc-Wing.txt");
                File.WriteAllText(wingFile, payload);
            }
        }

        private static double[] GetPlayerActiveVhfFreqs(object solo)
        {
            var result = new List<double>();
            try
            {
                object srs = _progSrsField?.GetValue(null);
                if (srs != null && solo != null)
                {
                    BindingFlags bf = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
                    uint unitId = Convert.ToUInt32(solo.GetType().GetField("Id", bf)?.GetValue(solo) ?? 0u);
                    if (unitId != 0)
                    {
                        var tuned = srs.GetType().GetMethod("TunedFreqs", bf)?.Invoke(srs, new object[] { unitId }) as double[];
                        if (tuned != null)
                        {
                            // Prefer the player's currently tuned SCR-522 VHF channel (100-160 MHz)
                            foreach (double f in tuned)
                                if (f >= 100.0 && f <= 160.0 && !result.Exists(x => Math.Abs(x - f) < 0.001))
                                    result.Add(f);
                            if (result.Count == 0)
                            {
                                foreach (double f in tuned)
                                    if (f > 1.0 && !result.Exists(x => Math.Abs(x - f) < 0.001))
                                        result.Add(f);
                            }
                        }
                    }
                }
            }
            catch { }

            if (result.Count == 0)
            {
                foreach (double f in new[] { _lastSrsTxFreq, _chA, _chB, _chC })
                    if (f > 1.0 && !result.Exists(x => Math.Abs(x - f) < 0.001))
                        result.Add(f);
            }
            return result.ToArray();
        }

        private static readonly ConcurrentDictionary<object, byte> _warbirdsOwnedTx = new();
        private static int _signOffIdx = 0;

        private static string GetSpokenCallsign(object solo)
        {
            try
            {
                if (solo != null)
                {
                    BindingFlags bf = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
                    string raw = solo.GetType().GetField("Callsign", bf)?.GetValue(solo) as string;
                    if (!string.IsNullOrWhiteSpace(raw))
                    {
                        string[] digits = { "zero", "one", "two", "three", "four", "five", "six", "seven", "eight", "niner" };
                        string s = Regex.Replace(raw.Replace("-", " "), @"\d", m => " " + digits[m.Value[0] - '0'] + " ");
                        return Regex.Replace(s, @"\s{2,}", " ").Trim();
                    }
                }
            }
            catch { }
            return "Flight";
        }

        private static void SetTowerPhase(object tw, string phaseName, string runway = null)
        {
            if (tw == null) return;
            try
            {
                BindingFlags bf = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
                Type twT = tw.GetType();
                Type phType = _dcsAsm?.GetType("DcsAtc.Phase");
                if (phType != null && Enum.TryParse(phType, phaseName, true, out object phVal))
                {
                    PropertyInfo phProp = twT.GetProperty("Phase", bf);
                    if (phProp != null && phProp.CanWrite) phProp.SetValue(tw, phVal);
                    twT.GetField("phase", bf)?.SetValue(tw, phVal);
                }
                if (!string.IsNullOrEmpty(runway))
                {
                    PropertyInfo rwProp = twT.GetProperty("Runway", bf);
                    if (rwProp != null && rwProp.CanWrite) rwProp.SetValue(tw, runway);
                    twT.GetField("<Runway>k__BackingField", bf)?.SetValue(tw, runway);
                    twT.GetField("landRw", bf)?.SetValue(tw, runway);
                }

                // Clear pending modern FAA deviations & update landing flags so stock Tower never yells "go around, no landing clearance" or "report final"!
                twT.GetField("devPend", bf)?.SetValue(tw, false);
                if (string.Equals(phaseName, "ClearedLand", StringComparison.OrdinalIgnoreCase))
                {
                    twT.GetField("landCall", bf)?.SetValue(tw, true);
                    twT.GetField("called", bf)?.SetValue(tw, true);
                    twT.GetField("baseCalled", bf)?.SetValue(tw, true);
                    twT.GetField("gearDown", bf)?.SetValue(tw, true);
                    twT.GetField("finAsked", bf)?.SetValue(tw, true);
                    twT.GetField("wentAround", bf)?.SetValue(tw, false);
                }
                else if (string.Equals(phaseName, "TaxiIn", StringComparison.OrdinalIgnoreCase) ||
                         string.Equals(phaseName, "Parked", StringComparison.OrdinalIgnoreCase))
                {
                    twT.GetField("taxiInTold", bf)?.SetValue(tw, true);
                    twT.GetField("vacDue", bf)?.SetValue(tw, false);
                    twT.GetField("vacRemFor", bf)?.SetValue(tw, 0.0);
                    twT.GetField("taxiDevFor", bf)?.SetValue(tw, 0.0);
                    twT.GetField("stoppedSince", bf)?.SetValue(tw, 0.0);
                }

                // Clear stale modern center-circle Expect prompt on active pilot
                object solo = GetActivePilot();
                solo?.GetType().GetField("Expect", bf)?.SetValue(solo, null);
            }
            catch { }
        }

        private static string NormalizeStationName(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return "";
            return Regex.Replace(name.Replace('-', ' '), @"\s{2,}", " ").Trim();
        }

        private static void EnqueuePilotVoice(string role, string text, double[] freqs = null)
        {
            try
            {
                object cfg = _progCfgField?.GetValue(null);
                string cfgPilotVoice = cfg?.GetType().GetProperty("PilotVoice")?.GetValue(cfg) as string ?? "";
                if (string.IsNullOrWhiteSpace(cfgPilotVoice)) return;

                object solo = GetActivePilot();
                object sayQ = _progSayQueueField?.GetValue(null);
                if (solo == null || sayQ == null || _progCrewTxMethod == null) return;
                object tx = _progCrewTxMethod.Invoke(null, new object[] { solo, text });
                if (tx == null) return;

                BindingFlags bf = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
                string soloCs = solo.GetType().GetField("Callsign", bf)?.GetValue(solo) as string ?? "Flight";

                _txRoleField?.SetValue(tx, string.IsNullOrWhiteSpace(role) ? "Tower" : role);
                _txStationField?.SetValue(tx, soloCs);
                _txPilotField?.SetValue(tx, true);
                _txPrioField?.SetValue(tx, 0);
                _txStressField?.SetValue(tx, false);
                LockPilotVoice(tx, soloCs, role, isPilot: true);

                if (_txFreqsField != null)
                {
                    double[] targetFreqs = (freqs != null && freqs.Length > 0) ? freqs : GetPlayerActiveVhfFreqs(solo);
                    if (targetFreqs.Length > 0)
                        _txFreqsField.SetValue(tx, targetFreqs);
                }

                _warbirdsOwnedTx[tx] = 1;
                MethodInfo addMethod = sayQ.GetType().GetMethod("Add", new Type[] { _txType });
                addMethod?.Invoke(sayQ, new object[] { tx });
            }
            catch { }
        }

        private static void EnqueueTowerVoice(string station, string text, double[] freqs = null, bool highPriority = false)
        {
            try
            {
                object solo = GetActivePilot();
                object sayQ = _progSayQueueField?.GetValue(null);
                if (solo == null || sayQ == null || _progCrewTxMethod == null) return;
                object tx = _progCrewTxMethod.Invoke(null, new object[] { solo, text });
                if (tx == null) return;

                string normStation = NormalizeStationName(station);
                _txRoleField?.SetValue(tx, "Tower");
                _txStationField?.SetValue(tx, normStation);
                _txStressField?.SetValue(tx, false);
                LockPilotVoice(tx, normStation, "Tower", false);

                if (_txFreqsField != null)
                {
                    double[] targetFreqs = (freqs != null && freqs.Length > 0) ? freqs : GetPlayerActiveVhfFreqs(solo);
                    if (targetFreqs.Length > 0)
                        _txFreqsField.SetValue(tx, targetFreqs);
                }
                if (highPriority && _txPrioField != null)
                    _txPrioField.SetValue(tx, 0);

                _warbirdsOwnedTx[tx] = 1;
                MethodInfo addMethod = sayQ.GetType().GetMethod("Add", new Type[] { _txType });
                addMethod?.Invoke(sayQ, new object[] { tx });
            }
            catch { }
        }

        private static object ResolveAirfieldForTowerCall(object solo, string spokenText, bool preferHome)
        {
            IList fields = _progFieldsField?.GetValue(null) as IList;

            // 1. If pilot explicitly named an airfield before "Tower" (e.g. "Azeville Tower, Mustang 1-1, inbound")
            if (!string.IsNullOrWhiteSpace(spokenText) && fields != null)
            {
                Match tm = Regex.Match(spokenText, @"\b([A-Za-z][A-Za-z0-9'\-\s]{2,32}?)\s+tower\b", RegexOptions.IgnoreCase);
                if (tm.Success)
                {
                    string cand = tm.Groups[1].Value.Trim();
                    object namedAf = FindFieldByName(fields, cand) ?? FindBestAirfieldFuzzy(fields, cand);
                    if (namedAf != null) return namedAf;
                }
            }

            // 2. Respect currently tuned SCR-522 crystal (Ch B = Arrival/Emergency, Ch A = Home/Takeoff)
            if (IsPlayerOnChannelB(solo))
            {
                object bAf = _emergencyLockedAf ?? _boundDestAf ?? _manualDestAf;
                if (bAf != null) return bAf;
            }
            if (preferHome && _boundHomeAf != null)
                return _boundHomeAf;

            // 3. Fallback: active/emergency/dest/home or nearest friendly airfield
            return _emergencyLockedAf ?? _boundDestAf ?? _manualDestAf ?? _boundHomeAf
                   ?? GetSoloActiveAirfield(solo) ?? FindNearestFriendlyAirfield(out _, out _);
        }

        private static DateTime _landingClearedAtUtc = DateTime.MinValue;
        private static DateTime _departedUntilUtc = DateTime.MinValue;
        private static bool _departedCalled = false;
        private static object _inboundCheckedAf = null;
        private static DateTime _inboundCheckedAtUtc = DateTime.MinValue;
        private static object _shortFinalFlareAf = null;
        private static string _shortFinalFlareAfName = "";
        private static DateTime _shortFinalFlareArmedAtUtc = DateTime.MinValue;
        private static bool _shortFinalFlareFired = false;

        private static bool IsLandingOrRollout()
        {
            return (DateTime.UtcNow - _landingClearedAtUtc).TotalMinutes < 10.0;
        }

        private static void CheckShortFinalConfirmFlare(bool wwii)
        {
            if (!wwii || _shortFinalFlareAf == null || _shortFinalFlareFired) return;
            try
            {
                double elapsedSec = (DateTime.UtcNow - _shortFinalFlareArmedAtUtc).TotalSeconds;
                if (elapsedSec > 600.0 || IsOnGround())
                {
                    _shortFinalFlareAf = null;
                    return;
                }
                // Wait at least 22s after initial inbound flares so close-in calls don't double-fire immediately
                if (elapsedSec < 22.0) return;

                if (!TryGetPlayerPos(out double px, out double pz)) return;
                double distNm = GetDistanceNmToAirfield(_shortFinalFlareAf, px, pz);
                if (distNm > 1.8) return;

                // Confirm pilot is descending onto final approach (<= 950 ft AGL — waits until below 1,100 ft break!)
                BindingFlags bf = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
                object tel = _progCurrentTelMethod?.Invoke(null, null);
                if (tel == null)
                {
                    object solo = GetActivePilot();
                    tel = solo?.GetType().GetField("Tel", bf)?.GetValue(solo);
                }
                if (tel != null)
                {
                    Type tt = tel.GetType();
                    object aglObj = tt.GetProperty("Agl", bf)?.GetValue(tel) ?? tt.GetField("Agl", bf)?.GetValue(tel)
                                 ?? tt.GetProperty("AltAgl", bf)?.GetValue(tel) ?? tt.GetField("AltAgl", bf)?.GetValue(tel);
                    if (aglObj != null && Convert.ToDouble(aglObj) > 950.0) return;
                }

                _shortFinalFlareFired = true;
                WriteDcsBanner($"[FLARE_GREEN:1.5] {_shortFinalFlareAfName}");
                try { File.AppendAllText(Path.Combine(AppContext.BaseDirectory, "atc-log.txt"), $"[Warbirds] Short-final confirming green Very flares -> {_shortFinalFlareAfName} ({distNm:F1} NM)\r\n"); } catch { }
            }
            catch { }
        }

        private static void HandleAirborneRunwayClear(bool fromWheel = false)
        {
            try
            {
                // Safety guard: if pilot is actually on the ground, route to ground runway-clear / taxi to parking
                if (IsOnGround())
                {
                    HandleGroundRunwayClear(fromWheel);
                    return;
                }

                object solo = GetActivePilot();
                // Always prefer the takeoff/home airfield first so adjacent Normandy strips (e.g. Deux Jumeaux 1 NM off Cricqueville) never hijack departure!
                object af = _boundHomeAf ?? GetSoloActiveAirfield(solo) ?? FindNearestFriendlyAirfield(out _, out _) ?? ResolveAirfieldForTowerCall(solo, null, preferHome: true);
                string afName = af != null ? (_afNameField?.GetValue(af) as string ?? "Home") : "Home";
                string afSpoken = NormalizeStationName(afName);
                string cs = GetSpokenCallsign(solo);

                _departedUntilUtc = DateTime.UtcNow.AddSeconds(1800);
                _departedCalled = true;
                _lastPilotTowerReqUtc = DateTime.UtcNow;

                if (solo != null && _progTowerForMethod != null)
                {
                    if (af != null) SetTowerPhase(_progTowerForMethod.Invoke(null, new object[] { solo, af }), "Away");
                    if (_boundHomeAf != null && !ReferenceEquals(_boundHomeAf, af))
                        SetTowerPhase(_progTowerForMethod.Invoke(null, new object[] { solo, _boundHomeAf }), "Away");
                    BindingFlags bf = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
                    object actTw = solo.GetType().GetField("Active", bf)?.GetValue(solo);
                    if (actTw != null) SetTowerPhase(actTw, "Away");
                }

                if (fromWheel)
                    EnqueuePilotVoice("Tower", $"{afSpoken} Tower, {cs}, clear of traffic.");

                string[] signOffs = new[]
                {
                    $"{cs}, {afSpoken} Tower, roger, clear of traffic. Switch to Fighter Control on Channel C. Good luck up there.",
                    $"{cs}, {afSpoken} Tower, roger, clear of traffic. Switch to Fighter Control on Channel C. Wishing you a safe flight.",
                    $"{cs}, {afSpoken} Tower, roger, clear of traffic. Contact Fighter Control on Channel C. Fly safe and good hunting."
                };
                string msg = signOffs[(_signOffIdx++) % signOffs.Length];
                EnqueueTowerVoice($"{afSpoken} Tower", msg);

                // Hand off active/pinned airfield cleanly to Channel B arrival (if set) AND immediately transfer
                // exclusive crystal ownership if Ch A == Ch B (e.g. both 124.00 MHz)!
                SyncCrystals(true);
                object nextDest = _boundDestAf ?? _manualDestAf;
                if (solo != null && nextDest != null && !ReferenceEquals(nextDest, af))
                    PinPlayerToAirfield(solo, nextDest);
            }
            catch { }
        }

        private static void HandleGroundRunwayClear(bool fromWheel = false)
        {
            try
            {
                _landingClearedAtUtc = DateTime.MinValue;
                _inboundCheckedAf = null;
                _emergencyLockedAf = null;
                _departedCalled = false;
                _commsQuiet = false;
                _lastPilotTowerReqUtc = DateTime.UtcNow;
                _shortFinalFlareAf = null;
                _shortFinalFlareFired = false;
                object solo = GetActivePilot();
                object af = FindNearestFriendlyAirfield(out _, out _) ?? ResolveAirfieldForTowerCall(solo, null, preferHome: false);
                string afName = af != null ? (_afNameField?.GetValue(af) as string ?? "Tower") : "Tower";
                string afSpoken = NormalizeStationName(afName);
                string cs = GetSpokenCallsign(solo);

                if (solo != null && af != null && _progTowerForMethod != null)
                {
                    object tw = _progTowerForMethod.Invoke(null, new object[] { solo, af });
                    // Transition directly to Parked so stock Tower never nags "request taxi" or "stopped on the taxiway" after our taxi-to-parking clearance!
                    SetTowerPhase(tw, "Parked");
                }

                if (fromWheel)
                    EnqueuePilotVoice("Tower", $"{afSpoken} Tower, {cs}, clear of the runway, taxi to parking.");

                EnqueueTowerVoice($"{afSpoken} Tower", $"{cs}, {afSpoken} Tower, roger, clear of the runway. Taxi to parking.");
            }
            catch { }
        }

        /// <summary>
        /// Reads live airborne aircraft within 6 NM of the target airfield from DcsAtc-State.txt (on-demand only, <0.2 ms)
        /// to give authentic 1944 local pattern traffic awareness on Inbound check-in.
        /// </summary>
        private static string DescribeLocalAirfieldTraffic(object af, object solo)
        {
            try
            {
                if (af == null || _afXField == null || _afZField == null) return "Pattern is clear.";
                double afX = Convert.ToDouble(_afXField.GetValue(af));
                double afZ = Convert.ToDouble(_afZField.GetValue(af));

                string myUnit = "";
                try
                {
                    BindingFlags bf = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
                    myUnit = solo?.GetType().GetField("Unit", bf)?.GetValue(solo) as string
                          ?? solo?.GetType().GetField("Name", bf)?.GetValue(solo) as string ?? "";
                }
                catch { }

                string statePath = Path.Combine(Path.GetTempPath(), "DcsAtc-State.txt");
                if (!File.Exists(statePath)) return "Pattern is clear.";

                string[] lines;
                using (var fs = new FileStream(statePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (var sr = new StreamReader(fs))
                    lines = sr.ReadToEnd().Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries);

                int nearCount = 0;
                double closestNm = double.MaxValue;
                double closestDx = 0, closestDz = 0;

                foreach (string ln in lines)
                {
                    if (ln.Length < 10) continue;
                    char tag = ln[0];
                    if (tag != 'T' && tag != 'P') continue;
                    string[] p = ln.Split(';');
                    double ux, uz;
                    bool inAir;
                    string uName = p.Length > 1 ? p[1] : "";
                    if (!string.IsNullOrEmpty(myUnit) && string.Equals(uName, myUnit, StringComparison.OrdinalIgnoreCase))
                        continue;

                    if (tag == 'T' && p.Length >= 10)
                    {
                        inAir = p[9] == "1";
                        if (!inAir) continue;
                        if (!double.TryParse(p[4], NumberStyles.Float, CultureInfo.InvariantCulture, out ux)) continue;
                        if (!double.TryParse(p[5], NumberStyles.Float, CultureInfo.InvariantCulture, out uz)) continue;
                    }
                    else if (tag == 'P' && p.Length >= 17)
                    {
                        inAir = p[16] == "1";
                        if (!inAir) continue;
                        if (!double.TryParse(p[6], NumberStyles.Float, CultureInfo.InvariantCulture, out ux)) continue;
                        if (!double.TryParse(p[7], NumberStyles.Float, CultureInfo.InvariantCulture, out uz)) continue;
                    }
                    else continue;

                    // Skip our own aircraft by proximity if unit name wasn't matched
                    if (TryGetPlayerPos(out double px, out double pz))
                    {
                        double pd = Math.Sqrt((ux - px) * (ux - px) + (uz - pz) * (uz - pz));
                        if (pd < 80.0) continue;
                    }

                    double dx = ux - afX, dz = uz - afZ;
                    double nm = Math.Sqrt(dx * dx + dz * dz) / 1852.0;
                    if (nm <= 6.0)
                    {
                        nearCount++;
                        if (nm < closestNm) { closestNm = nm; closestDx = dx; closestDz = dz; }
                    }
                }

                if (nearCount == 0) return "Pattern is clear.";
                if (nearCount == 1)
                {
                    if (closestNm < 1.0) return "Caution, one aircraft overhead the field.";
                    double brg = (Math.Atan2(closestDz, closestDx) * 180.0 / Math.PI + 360.0) % 360.0;
                    string card = brg switch
                    {
                        >= 337.5 or < 22.5 => "north",
                        < 67.5             => "northeast",
                        < 112.5            => "east",
                        < 157.5            => "southeast",
                        < 202.5            => "south",
                        < 247.5            => "southwest",
                        < 292.5            => "west",
                        _                  => "northwest"
                    };
                    int mi = Math.Max(1, (int)Math.Round(closestNm));
                    return $"Caution, one aircraft in the pattern, {mi} {(mi == 1 ? "mile" : "miles")} {card} of the field.";
                }
                return $"Caution, {nearCount} aircraft in the pattern.";
            }
            catch
            {
                return "Pattern is clear.";
            }
        }

        private static readonly HashSet<string> _spokenTowerTrafficEvents = new(StringComparer.OrdinalIgnoreCase);
        private static DateTime _lastProactiveTowerUtc = DateTime.MinValue;
        private static DateTime _lastTowerPollUtc = DateTime.MinValue;
        private static int _proactiveTowerCount;
        private static bool _clearCommsHintShown;
        private static bool _nightFlareAnnounced;

        private static string FormatWwiiTrafficClass(string rawType, int count)
        {
            string t = rawType ?? "";
            string s, p;
            if (t.IndexOf("C-47", StringComparison.OrdinalIgnoreCase) >= 0) { s = "a C-47 Skytrain"; p = "C-47 Skytrains"; }
            else if (t.IndexOf("B-17", StringComparison.OrdinalIgnoreCase) >= 0) { s = "a Flying Fortress"; p = "Flying Fortresses"; }
            else if (t.IndexOf("A-20", StringComparison.OrdinalIgnoreCase) >= 0) { s = "an A-20 Havoc"; p = "A-20 Havocs"; }
            else if (t.IndexOf("Ju-88", StringComparison.OrdinalIgnoreCase) >= 0) { s = "a Junkers 88"; p = "Junkers 88s"; }
            else if (t.IndexOf("P-51", StringComparison.OrdinalIgnoreCase) >= 0) { s = "a Mustang"; p = "Mustangs"; }
            else if (t.IndexOf("P-47", StringComparison.OrdinalIgnoreCase) >= 0) { s = "a Thunderbolt"; p = "Thunderbolts"; }
            else if (t.IndexOf("Spitfire", StringComparison.OrdinalIgnoreCase) >= 0) { s = "a Spitfire"; p = "Spitfires"; }
            else if (t.IndexOf("F4U", StringComparison.OrdinalIgnoreCase) >= 0) { s = "a Corsair"; p = "Corsairs"; }
            else if (t.IndexOf("Mosquito", StringComparison.OrdinalIgnoreCase) >= 0) { s = "a Mosquito"; p = "Mosquitos"; }
            else if (t.IndexOf("Bf-109", StringComparison.OrdinalIgnoreCase) >= 0) { s = "a Messerschmitt"; p = "Messerschmitts"; }
            else if (t.IndexOf("FW-190", StringComparison.OrdinalIgnoreCase) >= 0) { s = "a Focke-Wulf"; p = "Focke-Wulfs"; }
            else { s = "friendly traffic"; p = "friendly fighters"; }
            return count >= 2 ? $"a pair of {p}" : s;
        }

        /// <summary>
        /// Tasteful, strictly rate-limited WWII Tower traffic advisories on Channel A (Home) and Channel B (Arrival).
        /// Never speaks over queued transmissions, respects Clear Comms (_commsQuiet), and only calls high-value events
        /// (short final, takeoff roll, Channel B pattern entry, and night flare path active).
        /// </summary>
        private static void PollImportantTowerChatter(bool wwii)
        {
            try
            {
                if (!wwii || _commsQuiet) return;
                DateTime now = DateTime.UtcNow;
                if ((now - _lastTowerPollUtc).TotalSeconds < 4.0) return;
                _lastTowerPollUtc = now;

                if ((now - _startupUtc).TotalSeconds < 18.0) return;
                if ((now - _lastProactiveTowerUtc).TotalSeconds < 45.0) return;
                if ((now - _lastPilotTowerReqUtc).TotalSeconds < 20.0) return;

                // Never stack on top of any active or queued radio transmission
                object sayQ = _progSayQueueField?.GetValue(null);
                if (sayQ is ICollection col && col.Count > 0) return;

                object solo = GetActivePilot();
                if (solo == null || _afXField == null || _afZField == null) return;
                if (!TryGetPlayerPos(out double px, out double pz)) return;

                bool onA = IsPlayerOnChannelA(solo);
                bool onB = !onA && IsPlayerOnChannelB(solo);
                if (!onA && !onB) return;

                object targetAf = onA ? _boundHomeAf : (_emergencyLockedAf ?? _boundDestAf ?? _manualDestAf);
                double txFreq = onA ? _chA : _chB;
                if (targetAf == null || txFreq <= 0) return;

                double afX = Convert.ToDouble(_afXField.GetValue(targetAf));
                double afZ = Convert.ToDouble(_afZField.GetValue(targetAf));
                double playerNm = Math.Sqrt((px - afX) * (px - afX) + (pz - afZ) * (pz - afZ)) / 1852.0;
                if (playerNm > (onA ? 12.0 : 15.0)) return;

                string afName = _afNameField?.GetValue(targetAf) as string ?? "Airfield";
                string afSpoken = NormalizeStationName(afName);
                var info = GatherLandingFieldInfo(solo, targetAf);
                string rwyCue = !string.IsNullOrWhiteSpace(info.RwySpoken) ? $", runway {info.RwySpoken}" : "";

                // 1. One-time night flare path notice when Warclock lit the WWII runway flare path
                if (_wcNightLights && !_nightFlareAnnounced && playerNm <= 10.0)
                {
                    _nightFlareAnnounced = true;
                    _lastProactiveTowerUtc = now;
                    string windCue = !string.IsNullOrWhiteSpace(info.WindStr) ? $", {info.WindStr}" : "";
                    EnqueueTowerVoice($"{afSpoken} Tower", $"{afSpoken} Tower, flare path is lit{rwyCue}{windCue}.", new[] { txFreq });
                    return;
                }

                string statePath = Path.Combine(Path.GetTempPath(), "DcsAtc-State.txt");
                if (!File.Exists(statePath)) return;

                string myUnit = "", myGroup = "";
                try
                {
                    BindingFlags bf = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
                    myUnit = solo.GetType().GetField("Unit", bf)?.GetValue(solo) as string
                          ?? solo.GetType().GetField("Name", bf)?.GetValue(solo) as string ?? "";
                    int dash = myUnit.LastIndexOf('-');
                    if (dash > 0) myGroup = myUnit.Substring(0, dash);
                }
                catch { }

                string[] lines;
                using (var fs = new FileStream(statePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (var sr = new StreamReader(fs))
                    lines = sr.ReadToEnd().Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries);

                // Group nearby friendly AI units by group name so a 2-ship/4-ship triggers only ONE concise call
                var groups = new Dictionary<string, (string Type, int Count, double MinNm, double Ux, double Uz, double Alt, double Hdg, double Spd, bool InAir)>(StringComparer.OrdinalIgnoreCase);
                foreach (string ln in lines)
                {
                    if (ln.Length < 12 || ln[0] != 'T') continue;
                    string[] p = ln.Split(';');
                    if (p.Length < 12) continue;
                    string uName = p[1], gName = p[2], tName = p[3];
                    if (!string.IsNullOrEmpty(myUnit) && string.Equals(uName, myUnit, StringComparison.OrdinalIgnoreCase)) continue;
                    if (!string.IsNullOrEmpty(myGroup) && uName.StartsWith(myGroup + "-", StringComparison.OrdinalIgnoreCase)) continue;
                    if (int.TryParse(p[11], out int coal) && _crystalSide > 0 && coal != _crystalSide) continue;

                    if (!double.TryParse(p[4], NumberStyles.Float, CultureInfo.InvariantCulture, out double ux)) continue;
                    if (!double.TryParse(p[5], NumberStyles.Float, CultureInfo.InvariantCulture, out double uz)) continue;
                    if (!double.TryParse(p[6], NumberStyles.Float, CultureInfo.InvariantCulture, out double uAlt)) continue;
                    if (!double.TryParse(p[7], NumberStyles.Float, CultureInfo.InvariantCulture, out double uHdg)) continue;
                    if (!double.TryParse(p[8], NumberStyles.Float, CultureInfo.InvariantCulture, out double uSpd)) continue;
                    bool inAir = p[9] == "1";

                    double pd = Math.Sqrt((ux - px) * (ux - px) + (uz - pz) * (uz - pz));
                    if (pd < 80.0) continue; // skip self

                    double nm = Math.Sqrt((ux - afX) * (ux - afX) + (uz - afZ) * (uz - afZ)) / 1852.0;
                    if (nm > 6.5) continue;

                    string key = string.IsNullOrEmpty(gName) ? uName : gName;
                    if (groups.TryGetValue(key, out var ex))
                        groups[key] = nm < ex.MinNm ? (tName, ex.Count + 1, nm, ux, uz, uAlt, uHdg, uSpd, inAir) : (ex.Type, ex.Count + 1, ex.MinNm, ex.Ux, ex.Uz, ex.Alt, ex.Hdg, ex.Spd, ex.InAir);
                    else
                        groups[key] = (tName, 1, nm, ux, uz, uAlt, uHdg, uSpd, inAir);
                }

                bool playerOnGround = IsOnGround();
                string chosenMsg = null;
                string chosenKey = null;

                // Priority 1: Aircraft on short final (0.7 - 4.0 NM, low, heading toward airfield)
                foreach (var kv in groups)
                {
                    var g = kv.Value;
                    if (!g.InAir || g.MinNm < 0.7 || g.MinNm > 4.0 || g.Alt > 850.0) continue;
                    double toAf = Math.Atan2(afZ - g.Uz, afX - g.Ux);
                    double diff = Math.Abs(Math.Atan2(Math.Sin(toAf - g.Hdg), Math.Cos(toAf - g.Hdg)));
                    if (diff > 0.95) continue; // not heading toward field
                    string evKey = $"{afName}|{kv.Key}|fin";
                    if (_spokenTowerTrafficEvents.Contains(evKey)) continue;

                    string desc = FormatWwiiTrafficClass(g.Type, g.Count);
                    int mi = Math.Max(1, (int)Math.Round(g.MinNm));
                    chosenKey = evKey;
                    chosenMsg = playerOnGround
                        ? $"Attention all aircraft, {afSpoken} Tower, {desc} on {mi}-mile final{rwyCue}. Hold short."
                        : $"Traffic alert, {afSpoken} Tower, {desc} on {mi}-mile final{rwyCue}. Watch your spacing.";
                    break;
                }

                // Priority 2: Aircraft rolling / taking off on active runway
                if (chosenMsg == null)
                {
                    foreach (var kv in groups)
                    {
                        var g = kv.Value;
                        if (g.InAir || g.MinNm > 1.0 || g.Spd < 20.0) continue;
                        string evKey = $"{afName}|{kv.Key}|dep";
                        if (_spokenTowerTrafficEvents.Contains(evKey)) continue;

                        string desc = FormatWwiiTrafficClass(g.Type, g.Count);
                        chosenKey = evKey;
                        chosenMsg = $"{afSpoken} Tower, {desc} rolling{rwyCue}.";
                        break;
                    }
                }

                // Priority 3 (Channel B arrival awareness): Traffic entering the pattern 4 - 6.5 NM out
                if (chosenMsg == null && onB && !playerOnGround)
                {
                    foreach (var kv in groups)
                    {
                        var g = kv.Value;
                        if (!g.InAir || g.MinNm < 4.0 || g.MinNm > 6.5 || g.Alt > 1400.0) continue;
                        double toAf = Math.Atan2(afZ - g.Uz, afX - g.Ux);
                        double diff = Math.Abs(Math.Atan2(Math.Sin(toAf - g.Hdg), Math.Cos(toAf - g.Hdg)));
                        if (diff > 1.05) continue;
                        string evKey = $"{afName}|{kv.Key}|pat";
                        if (_spokenTowerTrafficEvents.Contains(evKey)) continue;

                        double brg = (Math.Atan2(g.Uz - afZ, g.Ux - afX) * 180.0 / Math.PI + 360.0) % 360.0;
                        string card = brg switch
                        {
                            >= 337.5 or < 22.5 => "north",
                            < 67.5             => "northeast",
                            < 112.5            => "east",
                            < 157.5            => "southeast",
                            < 202.5            => "south",
                            < 247.5            => "southwest",
                            < 292.5            => "west",
                            _                  => "northwest"
                        };
                        string desc = FormatWwiiTrafficClass(g.Type, g.Count);
                        int mi = Math.Max(4, (int)Math.Round(g.MinNm));
                        chosenKey = evKey;
                        chosenMsg = $"{afSpoken} Tower, traffic entering the pattern, {desc}, {mi} miles {card}{rwyCue}.";
                        break;
                    }
                }

                if (chosenMsg == null || chosenKey == null) return;
                _spokenTowerTrafficEvents.Add(chosenKey);
                _lastProactiveTowerUtc = now;
                _proactiveTowerCount++;
                EnqueueTowerVoice($"{afSpoken} Tower", chosenMsg, new[] { txFreq });

                // Gentle, non-intrusive Clear Comms cue once per busy field so player knows they can quiet chatter anytime
                if (_proactiveTowerCount == 2 && !_clearCommsHintShown)
                {
                    _clearCommsHintShown = true;
                    WriteDcsBanner("[TOWER TRAFFIC] Busy field — say 'Clear Comms' (or Radial Wheel -> Clear Comms) anytime to quiet Tower traffic calls.");
                }
            }
            catch { }
        }

        private static (string RwyCode, string RwySpoken, string WindStr, string AltStr, string PatternPhrase, object TowerObj)
            GatherLandingFieldInfo(object solo, object af)
        {
            object tw = (solo != null && _progTowerForMethod != null)
                ? _progTowerForMethod.Invoke(null, new object[] { solo, af })
                : null;

            BindingFlags bf = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
            object tel = _progCurrentTelMethod?.Invoke(null, null)
                      ?? solo?.GetType().GetField("Tel", bf)?.GetValue(solo);

            string rwyCode = "01", rwySpoken = "", windStr = "", altStr = "", handStr = "left";
            int patFt = 1100;

            try
            {
                string[] digits = { "zero", "one", "two", "three", "four", "five", "six", "seven", "eight", "niner" };
                if (tw != null && tel != null)
                {
                    rwyCode = tw.GetType().GetMethod("WindRunway", bf)?.Invoke(tw, new object[] { tel, false }) as string ?? "";
                    if (!string.IsNullOrEmpty(rwyCode))
                    {
                        var parts = new List<string>();
                        foreach (char c in rwyCode.ToUpperInvariant())
                        {
                            if (c >= '0' && c <= '9') parts.Add(digits[c - '0']);
                            else if (c == 'L') parts.Add("left");
                            else if (c == 'R') parts.Add("right");
                            else if (c == 'C') parts.Add("center");
                        }
                        rwySpoken = parts.Count > 0 ? string.Join(" ", parts) : rwyCode;
                    }

                    string rawWind = _progWindSayMethod?.Invoke(null, new object[] { af }) as string;
                    if (string.IsNullOrWhiteSpace(rawWind))
                        rawWind = tw.GetType().GetMethod("Wind", bf)?.Invoke(tw, new object[] { tel }) as string ?? "";
                    if (!string.IsNullOrWhiteSpace(rawWind))
                        windStr = ConvertKnotsToMph(rawWind).Trim().Trim(',', '.', ' ');

                    double hpa = 0;
                    try
                    {
                        object fq = _progFieldQnhOfMethod?.Invoke(null, new object[] { af });
                        if (fq != null) hpa = Convert.ToDouble(fq);
                    }
                    catch { }
                    if (hpa <= 800.0 || hpa >= 1100.0)
                    {
                        object hpaObj = tw.GetType().GetMethod("QnhHpa", bf)?.Invoke(tw, new object[] { tel });
                        if (hpaObj != null) hpa = Convert.ToDouble(hpaObj);
                    }
                    if (hpa > 800.0 && hpa < 1100.0)
                    {
                        int inhg100 = (int)Math.Round((hpa / 33.8638866667) * 100.0);
                        string s4 = inhg100.ToString("D4", CultureInfo.InvariantCulture);
                        altStr = $"altimeter {digits[s4[0] - '0']} {digits[s4[1] - '0']} {digits[s4[2] - '0']} {digits[s4[3] - '0']}";
                    }
                    if (string.IsNullOrWhiteSpace(altStr))
                    {
                        string rawQnh = tw.GetType().GetMethod("Qnh", bf)?.Invoke(tw, new object[] { tel }) as string ?? "";
                        if (!string.IsNullOrWhiteSpace(rawQnh))
                            altStr = Regex.Replace(rawQnh, @"\bQ[NF][HE]\s+[^,]+,\s*", "", RegexOptions.IgnoreCase).Trim().TrimEnd('.', ',');
                    }
                }

                if (!string.IsNullOrEmpty(rwyCode))
                {
                    string h = af.GetType().GetMethod("Hand", bf)?.Invoke(af, new object[] { rwyCode }) as string;
                    if (!string.IsNullOrWhiteSpace(h)) handStr = h.Trim();
                }
                object pf = af.GetType().GetField("PatternFt", bf)?.GetValue(af);
                if (pf != null && Convert.ToDouble(pf) > 200)
                    patFt = (int)Math.Round(Convert.ToDouble(pf));
            }
            catch { }

            string patternPhrase = handStr.EndsWith("hand", StringComparison.OrdinalIgnoreCase)
                ? $"{handStr} pattern at {patFt} feet"
                : $"{handStr} hand pattern at {patFt} feet";

            return (rwyCode, rwySpoken, windStr, altStr, patternPhrase, tw);
        }

        private static void HandleInboundCheckIn(string spokenText, bool fromWheel = false)
        {
            try
            {
                object solo = GetActivePilot();
                object af = ResolveAirfieldForTowerCall(solo, spokenText, preferHome: false);
                if (af == null) return;

                // Smart shortcut: if already inside 4 NM of the strip, clear straight to land + flares!
                double distNm = 999.0;
                int hdg = 0;
                if (TryGetPlayerPos(out double px, out double pz))
                {
                    distNm = GetDistanceNmToAirfield(af, px, pz);
                    hdg = GetHeadingToAirfield(af, px, pz);
                    if (distNm <= 4.0)
                    {
                        HandleRequestPermissionToLand(spokenText, fromWheel);
                        return;
                    }
                }

                string afName = _afNameField?.GetValue(af) as string ?? "Airfield";
                string afSpoken = NormalizeStationName(afName);
                string cs = GetSpokenCallsign(solo);
                PinPlayerToAirfield(solo, af);
                var info = GatherLandingFieldInfo(solo, af);

                _inboundCheckedAf = af;
                _inboundCheckedAtUtc = DateTime.UtcNow;
                _departedCalled = false;
                _commsQuiet = false;
                _lastPilotTowerReqUtc = DateTime.UtcNow;

                string posCue = "";
                if (distNm > 1.5 && distNm < 120.0)
                {
                    int roundedNm = Math.Max(1, (int)Math.Round(distNm));
                    posCue = $" Field is {roundedNm} miles, heading {SpellHeading3(hdg)}.";
                }

                var infoParts = new List<string>();
                if (!string.IsNullOrWhiteSpace(info.RwySpoken))
                    infoParts.Add($"Runway {info.RwySpoken} in use, {info.PatternPhrase}");
                else
                    infoParts.Add(info.PatternPhrase);
                if (!string.IsNullOrWhiteSpace(info.WindStr)) infoParts.Add(info.WindStr);
                if (!string.IsNullOrWhiteSpace(info.AltStr)) infoParts.Add(info.AltStr);

                string trafficNote = DescribeLocalAirfieldTraffic(af, solo);
                string msg = $"{cs}, {afSpoken} Tower, roger inbound.{posCue} {string.Join(", ", infoParts)}. {trafficNote} Call for landing when in sight.";
                msg = Regex.Replace(msg, @",\s*,+", ",");
                msg = Regex.Replace(msg, @"\s{2,}", " ").Trim();

                if (fromWheel)
                    EnqueuePilotVoice("Tower", $"{afSpoken} Tower, {cs}, inbound.");

                EnqueueTowerVoice($"{afSpoken} Tower", msg);
            }
            catch { }
        }

        private static void HandleRequestPermissionToLand(string spokenText, bool fromWheel = false)
        {
            try
            {
                object solo = GetActivePilot();
                object af = ResolveAirfieldForTowerCall(solo, spokenText, preferHome: false);
                if (af == null) return;

                bool alreadyInbound = ReferenceEquals(_inboundCheckedAf, af)
                    && (DateTime.UtcNow - _inboundCheckedAtUtc).TotalMinutes < 10.0;

                _landingClearedAtUtc = DateTime.UtcNow;
                _departedCalled = false;
                _lastPilotTowerReqUtc = DateTime.UtcNow;
                string afName = _afNameField?.GetValue(af) as string ?? "Airfield";
                string afSpoken = NormalizeStationName(afName);
                string cs = GetSpokenCallsign(solo);

                PinPlayerToAirfield(solo, af);
                var info = GatherLandingFieldInfo(solo, af);

                // Transition DCS-ATC Tower phase to ClearedLand so rollout grading & TaxiIn flow cleanly with zero nagging!
                SetTowerPhase(info.TowerObj, "ClearedLand", info.RwyCode);

                string msg;
                if (alreadyInbound)
                {
                    // Already received heading, pattern, and altimeter on Inbound — keep landing clearance crisp!
                    var shortParts = new List<string>();
                    if (!string.IsNullOrWhiteSpace(info.RwySpoken))
                        shortParts.Add($"cleared to land runway {info.RwySpoken}");
                    else
                        shortParts.Add("cleared to land");
                    if (!string.IsNullOrWhiteSpace(info.WindStr)) shortParts.Add(info.WindStr);
                    msg = $"{cs}, {afSpoken} Tower, {string.Join(", ", shortParts)}, green flare.";
                }
                else
                {
                    // Full 1-call landing clearance when pilot skipped Inbound or called Inbound inside 4 NM
                    string posCue = "";
                    if (TryGetPlayerPos(out double px, out double pz))
                    {
                        double distNm = GetDistanceNmToAirfield(af, px, pz);
                        int hdg = GetHeadingToAirfield(af, px, pz);
                        if (distNm > 1.5 && distNm < 120.0)
                        {
                            int roundedNm = Math.Max(1, (int)Math.Round(distNm));
                            posCue = $" Field is {roundedNm} miles, heading {SpellHeading3(hdg)}.";
                        }
                    }

                    var infoParts = new List<string>();
                    if (!string.IsNullOrWhiteSpace(info.RwySpoken))
                        infoParts.Add($"Runway {info.RwySpoken} in use, {info.PatternPhrase}");
                    else
                        infoParts.Add(info.PatternPhrase);
                    if (!string.IsNullOrWhiteSpace(info.WindStr)) infoParts.Add(info.WindStr);
                    if (!string.IsNullOrWhiteSpace(info.AltStr)) infoParts.Add(info.AltStr);

                    msg = $"{cs}, {afSpoken} Tower, roger inbound.{posCue} {string.Join(", ", infoParts)}. Cleared to land, green flare.";
                }
                msg = Regex.Replace(msg, @",\s*,+", ",");
                msg = Regex.Replace(msg, @"\s{2,}", " ").Trim();

                // Time green Very flares so they arc up RIGHT as Tower finishes saying "cleared to land, green flare!"
                // (Piper at Tempo 0.85 speaks ~16-18 chars/sec, plus ~4.0s pilot call when triggered from radial wheel)
                double flareDelay = Math.Round((fromWheel ? 4.0 : 0.0) + Math.Clamp(msg.Length / 18.0, 4.0, 11.0), 1);
                WriteDcsBanner($"[FLARE_GREEN:{flareDelay.ToString("F1", CultureInfo.InvariantCulture)}] {afName}");
                _shortFinalFlareAf = af;
                _shortFinalFlareAfName = afName;
                _shortFinalFlareArmedAtUtc = DateTime.UtcNow;
                _shortFinalFlareFired = false;

                if (fromWheel)
                    EnqueuePilotVoice("Tower", $"{afSpoken} Tower, {cs}, request permission to land.");

                EnqueueTowerVoice($"{afSpoken} Tower", msg);
            }
            catch { }
        }

        private static void EnqueueFighterControlVoice(string text)
        {
            try
            {
                object solo = GetActivePilot();
                object sayQ = _progSayQueueField?.GetValue(null);
                if (solo == null || sayQ == null || _progCrewTxMethod == null) return;
                object tx = _progCrewTxMethod.Invoke(null, new object[] { solo, text });
                if (tx == null) return;

                _txRoleField?.SetValue(tx, "AWACS");
                _txStationField?.SetValue(tx, "Fighter Control");
                _txStressField?.SetValue(tx, false);
                LockPilotVoice(tx, "Fighter Control", "AWACS", false);

                if (_txFreqsField != null)
                {
                    double[] targetFreqs = _chC > 0 ? new double[] { _chC } : GetPlayerActiveVhfFreqs(solo);
                    if (targetFreqs.Length > 0)
                        _txFreqsField.SetValue(tx, targetFreqs);
                }

                _warbirdsOwnedTx[tx] = 1;
                MethodInfo addMethod = sayQ.GetType().GetMethod("Add", new Type[] { _txType });
                addMethod?.Invoke(sayQ, new object[] { tx });
            }
            catch { }
        }

        private static string DescribeGroundCategory(string cat, bool moving)
        {
            return (cat ?? "ground").ToLowerInvariant() switch
            {
                "tanks"     => moving ? "enemy tank movement" : "enemy tanks",
                "armor"     => moving ? "an enemy armored column on the move" : "enemy armor",
                "convoy"    => moving ? "an enemy truck convoy on the move" : "enemy transport vehicles",
                "flak"      => "an enemy flak battery",
                "artillery" => "enemy artillery",
                "trains"    => moving ? "an enemy supply train moving" : "an enemy train",
                "ships"     => moving ? "enemy shipping underway" : "enemy vessels",
                "infantry"  => moving ? "enemy troop movement" : "enemy troops",
                _           => moving ? "enemy ground movement" : "enemy ground forces"
            };
        }

        private static string DescribeRelativeSector(int targetHdgDeg, double playerHdgDeg)
        {
            double diff = ((targetHdgDeg - playerHdgDeg + 540.0) % 360.0) - 180.0;
            if (Math.Abs(diff) <= 35.0) return "ahead";
            if (Math.Abs(diff) >= 145.0) return "behind you";
            return diff > 0 ? "to your right" : "to your left";
        }

        private static void HandleGroundTargetReport(bool fromWheel = false)
        {
            try
            {
                object solo = GetActivePilot();
                string cs = GetSpokenCallsign(solo);
                double[] gciFreqs = _chC > 0 ? new double[] { _chC } : GetPlayerActiveVhfFreqs(solo);
                if (fromWheel)
                    EnqueuePilotVoice("AWACS", $"Fighter Control, {cs}, request ground target report.", gciFreqs);

                if (!TryGetPlayerPos(out double px, out double pz))
                {
                    EnqueueFighterControlVoice($"{cs}, Fighter Control, no ground target reports in your sector.");
                    return;
                }

                double playerHdg = 0;
                bool hasHdg = false;
                try
                {
                    BindingFlags bf = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
                    object tel = _progCurrentTelMethod?.Invoke(null, null)
                              ?? solo?.GetType().GetField("Tel", bf)?.GetValue(solo);
                    object hObj = tel?.GetType().GetProperty("Hdg", bf)?.GetValue(tel)
                               ?? tel?.GetType().GetField("Hdg", bf)?.GetValue(tel);
                    if (hObj != null) { playerHdg = Convert.ToDouble(hObj); hasHdg = true; }
                }
                catch { }

                string tmpRoot = Path.GetTempPath();
                string[] candidates = new[]
                {
                    Path.Combine(tmpRoot, "DCS", "DcsAtc-WarbirdsGround.txt"),
                    Path.Combine(tmpRoot, "DCS.openbeta", "DcsAtc-WarbirdsGround.txt"),
                    Path.Combine(tmpRoot, "DcsAtc-WarbirdsGround.txt")
                };
                string path = null;
                DateTime mtime = DateTime.MinValue;
                foreach (string c in candidates)
                {
                    if (File.Exists(c))
                    {
                        DateTime t = File.GetLastWriteTimeUtc(c);
                        if (t > mtime) { mtime = t; path = c; }
                    }
                }

                string bestCat = null;
                bool bestMoving = false;
                double bestDistNm = double.MaxValue;
                int bestHdg = 360;
                double bestGx = 0, bestGz = 0;

                if (path != null && (DateTime.UtcNow - mtime).TotalSeconds <= 90.0)
                {
                    foreach (string raw in File.ReadAllLines(path))
                    {
                        if (string.IsNullOrWhiteSpace(raw)) continue;
                        string[] parts = raw.Split('|');
                        if (parts.Length < 6) continue;
                        if (!int.TryParse(parts[0], out int side)) continue;
                        if (_crystalSide != 0 && side != _crystalSide) continue;
                        string cat = parts[1].Trim();
                        bool moving = parts[3].Trim() == "1";
                        if (!double.TryParse(parts[4], NumberStyles.Float, CultureInfo.InvariantCulture, out double gx)) continue;
                        if (!double.TryParse(parts[5], NumberStyles.Float, CultureInfo.InvariantCulture, out double gz)) continue;

                        double dx = gx - px;
                        double dz = gz - pz;
                        double distNm = Math.Sqrt(dx * dx + dz * dz) / 1852.0;
                        if (distNm > 60.0) continue;

                        if (distNm < bestDistNm)
                        {
                            bestDistNm = distNm;
                            bestCat = cat;
                            bestMoving = moving;
                            bestGx = gx;
                            bestGz = gz;
                            int h = (int)Math.Round((Math.Atan2(dz, dx) * 180.0 / Math.PI + 360.0) % 360.0);
                            bestHdg = h == 0 ? 360 : h;
                        }
                    }
                }

                string radarWarn = (_wcActive && _wcRadarsTotal > 0 && _wcRadarsAlive == 0)
                    ? " Radar net is down, visual Observer Corps plots only."
                    : "";

                if (_wcActive && !string.IsNullOrWhiteSpace(_wcTargetName))
                {
                    double tdx = _wcTargetX - px, tdz = _wcTargetZ - pz;
                    double tDistNm = Math.Sqrt(tdx * tdx + tdz * tdz) / 1852.0;
                    if (tDistNm <= 85.0)
                    {
                        int tHdg = (int)Math.Round((Math.Atan2(tdz, tdx) * 180.0 / Math.PI + 360.0) % 360.0);
                        if (tHdg == 0) tHdg = 360;
                        int tNm = Math.Max(1, (int)Math.Round(tDistNm));
                        string tMile = tNm == 1 ? "mile" : "miles";
                        string tRel = hasHdg ? (" " + DescribeRelativeSector(tHdg, playerHdg)) : "";
                        string flakCue = !string.IsNullOrWhiteSpace(_wcFlak) ? $" Expect heavy flak near {_wcFlak}." : "";
                        string extra = "";
                        if (bestCat != null && bestDistNm <= 40.0)
                        {
                            double sepNm = Math.Sqrt((bestGx - _wcTargetX) * (bestGx - _wcTargetX) + (bestGz - _wcTargetZ) * (bestGz - _wcTargetZ)) / 1852.0;
                            if (sepNm > 2.0)
                            {
                                int rNm = Math.Max(1, (int)Math.Round(bestDistNm));
                                extra = $" Also, {DescribeGroundCategory(bestCat, bestMoving)} {rNm} {(rNm == 1 ? "mile" : "miles")}, heading {SpellHeading3(bestHdg)}.";
                            }
                        }
                        EnqueueFighterControlVoice($"{cs}, Fighter Control, your objective {_wcTargetName} is {tNm} {tMile}{tRel}, heading {SpellHeading3(tHdg)}.{flakCue}{extra}{radarWarn}");
                        return;
                    }
                }

                if (bestCat == null)
                {
                    EnqueueFighterControlVoice($"{cs}, Fighter Control, no ground target reports in your sector.{radarWarn}");
                    return;
                }

                string desc = DescribeGroundCategory(bestCat, bestMoving);
                int roundedNm = Math.Max(1, (int)Math.Round(bestDistNm));
                string mileWord = roundedNm == 1 ? "mile" : "miles";
                string rel = hasHdg ? (" " + DescribeRelativeSector(bestHdg, playerHdg)) : "";
                string msg = $"{cs}, Fighter Control, we have a report of {desc} {roundedNm} {mileWord}{rel}, heading {SpellHeading3(bestHdg)}.{radarWarn}";
                EnqueueFighterControlVoice(msg);
            }
            catch { }
        }

        private static string PickGroundIntelFile()
        {
            string tmpRoot = Path.GetTempPath();
            string[] candidates = new[]
            {
                Path.Combine(tmpRoot, "DCS", "DcsAtc-WarbirdsGround.txt"),
                Path.Combine(tmpRoot, "DCS.openbeta", "DcsAtc-WarbirdsGround.txt"),
                Path.Combine(tmpRoot, "DcsAtc-WarbirdsGround.txt")
            };
            string bestPath = null;
            DateTime bestTime = DateTime.MinValue;
            foreach (string c in candidates)
            {
                if (File.Exists(c))
                {
                    DateTime t = File.GetLastWriteTimeUtc(c);
                    if (t > bestTime) { bestTime = t; bestPath = c; }
                }
            }
            return bestPath;
        }

        private static void WriteDcsTargetSmoke(double x, double z, int color = 3)
        {
            try
            {
                string payload = string.Format(CultureInfo.InvariantCulture, "{0:F1}|{1:F1}|{2}\n", x, z, color);
                string tmpRoot = Path.GetTempPath();
                string dcsTmp = Path.Combine(tmpRoot, "DCS");
                if (Directory.Exists(dcsTmp))
                    File.WriteAllText(Path.Combine(dcsTmp, "DcsAtc-WarbirdsSmoke.txt"), payload);
                string obTmp = Path.Combine(tmpRoot, "DCS.openbeta");
                if (Directory.Exists(obTmp))
                    File.WriteAllText(Path.Combine(obTmp, "DcsAtc-WarbirdsSmoke.txt"), payload);
            }
            catch { }
        }

        private static void HandleToggleClearComms(bool fromWheel = false, bool? forceQuiet = null)
        {
            try
            {
                object solo = GetActivePilot();
                string cs = GetSpokenCallsign(solo);
                _commsQuiet = forceQuiet ?? !_commsQuiet;

                bool onGci = (_chC > 0 && Math.Abs(_lastSrsTxFreq - _chC) < 0.02);
                if (onGci)
                {
                    double[] gciFreqs = _chC > 0 ? new double[] { _chC } : GetPlayerActiveVhfFreqs(solo);
                    _lastPilotGciReqUtc = DateTime.UtcNow;
                    if (fromWheel)
                    {
                        string callTxt = _commsQuiet
                            ? $"Fighter Control, {cs}, clear comms, standing by."
                            : $"Fighter Control, {cs}, resuming comms.";
                        EnqueuePilotVoice("AWACS", callTxt, gciFreqs);
                    }
                    string reply = _commsQuiet
                        ? $"{cs}, Fighter Control, roger, clear comms. Standing by until you call."
                        : $"{cs}, Fighter Control, roger, resuming normal advisories.";
                    EnqueueFighterControlVoice(reply);
                }
                else
                {
                    object af = ResolveAirfieldForTowerCall(solo, null, preferHome: _departedCalled == false);
                    string afName = af != null ? (_afNameField?.GetValue(af) as string ?? "Tower") : "Tower";
                    string afSpoken = NormalizeStationName(afName);
                    _lastPilotTowerReqUtc = DateTime.UtcNow;
                    if (fromWheel)
                    {
                        string callTxt = _commsQuiet
                            ? $"{afSpoken} Tower, {cs}, clear comms, standing by."
                            : $"{afSpoken} Tower, {cs}, resuming comms.";
                        EnqueuePilotVoice("Tower", callTxt);
                    }
                    string reply = _commsQuiet
                        ? $"{cs}, {afSpoken} Tower, roger, clear comms. Standing by until you call."
                        : $"{cs}, {afSpoken} Tower, roger, resuming normal advisories.";
                    EnqueueTowerVoice($"{afSpoken} Tower", reply);
                }
            }
            catch { }
        }

        private static void HandleRequestTargetSmoke(bool fromWheel = false)
        {
            try
            {
                object solo = GetActivePilot();
                string cs = GetSpokenCallsign(solo);
                double[] gciFreqs = _chC > 0 ? new double[] { _chC } : GetPlayerActiveVhfFreqs(solo);
                _lastPilotGciReqUtc = DateTime.UtcNow;

                if (fromWheel)
                    EnqueuePilotVoice("AWACS", $"Fighter Control, {cs}, request smoke on target.", gciFreqs);

                if (!TryGetPlayerPos(out double px, out double pz))
                {
                    EnqueueFighterControlVoice($"{cs}, Fighter Control, negative, no position plot available.");
                    return;
                }
                double playerHdg = 0;
                bool hasHdg = false;
                try
                {
                    BindingFlags bf = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
                    object tel = _progCurrentTelMethod?.Invoke(null, null)
                              ?? solo?.GetType().GetField("Tel", bf)?.GetValue(solo);
                    object hObj = tel?.GetType().GetProperty("Hdg", bf)?.GetValue(tel)
                               ?? tel?.GetType().GetField("Hdg", bf)?.GetValue(tel);
                    if (hObj != null) { playerHdg = Convert.ToDouble(hObj); hasHdg = true; }
                }
                catch { }

                var liveTargets = new List<(string Cat, double X, double Z)>();
                string path = PickGroundIntelFile();
                if (path != null)
                {
                    foreach (string raw in File.ReadAllLines(path))
                    {
                        if (string.IsNullOrWhiteSpace(raw)) continue;
                        string[] parts = raw.Split('|');
                        if (parts.Length < 6) continue;
                        if (!int.TryParse(parts[0], out int side)) continue;
                        if (_crystalSide != 0 && side != _crystalSide) continue;
                        if (!double.TryParse(parts[4], NumberStyles.Float, CultureInfo.InvariantCulture, out double gx)) continue;
                        if (!double.TryParse(parts[5], NumberStyles.Float, CultureInfo.InvariantCulture, out double gz)) continue;
                        liveTargets.Add((parts[1].Trim(), gx, gz));
                    }
                }

                double tx = 0, tz = 0;
                string label = null;

                if (_wcActive && !string.IsNullOrWhiteSpace(_wcTargetName))
                {
                    double tDistNm = Math.Sqrt((_wcTargetX - px) * (_wcTargetX - px) + (_wcTargetZ - pz) * (_wcTargetZ - pz)) / 1852.0;
                    if (tDistNm <= 85.0)
                    {
                        tx = _wcTargetX;
                        tz = _wcTargetZ;
                        label = _wcTargetName;
                        // Snap to closest live hostile column/unit within 5 NM so moving convoys get exact smoke
                        double bestSnap = 5.0 * 1852.0;
                        foreach (var g in liveTargets)
                        {
                            double sd = Math.Sqrt((g.X - _wcTargetX) * (g.X - _wcTargetX) + (g.Z - _wcTargetZ) * (g.Z - _wcTargetZ));
                            if (sd < bestSnap) { bestSnap = sd; tx = g.X; tz = g.Z; }
                        }
                    }
                }

                if (label == null)
                {
                    double bestNm = 25.0;
                    foreach (var g in liveTargets)
                    {
                        double nm = Math.Sqrt((g.X - px) * (g.X - px) + (g.Z - pz) * (g.Z - pz)) / 1852.0;
                        if (nm < bestNm)
                        {
                            bestNm = nm;
                            tx = g.X;
                            tz = g.Z;
                            label = DescribeGroundCategory(g.Cat, false);
                        }
                    }
                }

                if (label == null)
                {
                    EnqueueFighterControlVoice($"{cs}, Fighter Control, no ground observer in position to mark a target in your sector.");
                    return;
                }

                WriteDcsTargetSmoke(tx, tz, 3);
                double dx = tx - px, dz = tz - pz;
                double distNm = Math.Sqrt(dx * dx + dz * dz) / 1852.0;
                int hdg = (int)Math.Round((Math.Atan2(dz, dx) * 180.0 / Math.PI + 360.0) % 360.0);
                if (hdg == 0) hdg = 360;
                int roundedNm = Math.Max(1, (int)Math.Round(distNm));
                string mileWord = roundedNm == 1 ? "mile" : "miles";
                string rel = hasHdg ? (" " + DescribeRelativeSector(hdg, playerHdg)) : "";

                EnqueueFighterControlVoice($"{cs}, Fighter Control, ground recon popping orange smoke on {label}, {roundedNm} {mileWord}{rel}, heading {SpellHeading3(hdg)}.");
            }
            catch { }
        }

        private static bool TryGetPlayerHeading(object solo, out double hdg)
        {
            hdg = 0;
            try
            {
                BindingFlags bf = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
                object tel = _progCurrentTelMethod?.Invoke(null, null)
                          ?? solo?.GetType().GetField("Tel", bf)?.GetValue(solo);
                object hObj = tel?.GetType().GetProperty("Hdg", bf)?.GetValue(tel)
                           ?? tel?.GetType().GetField("Hdg", bf)?.GetValue(tel);
                if (hObj != null) { hdg = Convert.ToDouble(hObj); return true; }
            }
            catch { }
            return false;
        }

        private static object ResolveArrivalOrHomeAirfield(object solo, string spokenText = null)
        {
            IList fields = _progFieldsField?.GetValue(null) as IList;
            if (!string.IsNullOrWhiteSpace(spokenText) && fields != null)
            {
                Match fm = Regex.Match(spokenText, @"\b(?:at|for|over|to)\s+([A-Za-z][A-Za-z0-9'\-\s]{2,28})$", RegexOptions.IgnoreCase);
                if (fm.Success)
                {
                    string cand = fm.Groups[1].Value.Trim();
                    if (!Regex.IsMatch(cand, @"^(?:arrival|home|base|landing|target|the\s+target|the\s+field|the\s+airfield|me|us)$", RegexOptions.IgnoreCase))
                    {
                        object named = FindFieldByName(fields, cand) ?? FindBestAirfieldFuzzy(fields, cand);
                        if (named != null) return named;
                    }
                }
            }
            return _emergencyLockedAf ?? _boundDestAf ?? _manualDestAf ?? _boundHomeAf
                   ?? GetSoloActiveAirfield(solo) ?? FindNearestFriendlyAirfield(out _, out _);
        }

        private static void HandleRequestTargetFlare(bool fromWheel = false)
        {
            try
            {
                object solo = GetActivePilot();
                string cs = GetSpokenCallsign(solo);
                double[] gciFreqs = _chC > 0 ? new double[] { _chC } : GetPlayerActiveVhfFreqs(solo);
                _lastPilotGciReqUtc = DateTime.UtcNow;

                if (fromWheel)
                    EnqueuePilotVoice("AWACS", $"Fighter Control, {cs}, request flare near target.", gciFreqs);

                if (!TryGetPlayerPos(out double px, out double pz))
                {
                    EnqueueFighterControlVoice($"{cs}, Fighter Control, negative, no position plot available.");
                    return;
                }
                bool hasHdg = TryGetPlayerHeading(solo, out double playerHdg);

                var liveTargets = new List<(string Cat, double X, double Z)>();
                string path = PickGroundIntelFile();
                if (path != null)
                {
                    foreach (string raw in File.ReadAllLines(path))
                    {
                        if (string.IsNullOrWhiteSpace(raw)) continue;
                        string[] parts = raw.Split('|');
                        if (parts.Length < 6) continue;
                        if (!int.TryParse(parts[0], out int side)) continue;
                        if (_crystalSide != 0 && side != _crystalSide) continue;
                        if (!double.TryParse(parts[4], NumberStyles.Float, CultureInfo.InvariantCulture, out double gx)) continue;
                        if (!double.TryParse(parts[5], NumberStyles.Float, CultureInfo.InvariantCulture, out double gz)) continue;
                        liveTargets.Add((parts[1].Trim(), gx, gz));
                    }
                }

                double tx = 0, tz = 0;
                string label = null;

                if (_wcActive && !string.IsNullOrWhiteSpace(_wcTargetName))
                {
                    double tDistNm = Math.Sqrt((_wcTargetX - px) * (_wcTargetX - px) + (_wcTargetZ - pz) * (_wcTargetZ - pz)) / 1852.0;
                    if (tDistNm <= 85.0)
                    {
                        tx = _wcTargetX;
                        tz = _wcTargetZ;
                        label = _wcTargetName;
                        double bestSnap = 5.0 * 1852.0;
                        foreach (var g in liveTargets)
                        {
                            double sd = Math.Sqrt((g.X - _wcTargetX) * (g.X - _wcTargetX) + (g.Z - _wcTargetZ) * (g.Z - _wcTargetZ));
                            if (sd < bestSnap) { bestSnap = sd; tx = g.X; tz = g.Z; }
                        }
                    }
                }

                if (label == null)
                {
                    double bestNm = 40.0;
                    foreach (var g in liveTargets)
                    {
                        double nm = Math.Sqrt((g.X - px) * (g.X - px) + (g.Z - pz) * (g.Z - pz)) / 1852.0;
                        if (nm < bestNm)
                        {
                            bestNm = nm;
                            tx = g.X;
                            tz = g.Z;
                            label = DescribeGroundCategory(g.Cat, false);
                        }
                    }
                }

                if (label == null)
                {
                    EnqueueFighterControlVoice($"{cs}, Fighter Control, no ground spotter in position to fire a target flare in your sector.");
                    return;
                }

                // Trigger 2 Yellow Very flares near the target (color 3 = Yellow)
                WriteDcsBanner(string.Format(CultureInfo.InvariantCulture, "[FLARE_POS:{0:F1}|{1:F1}|3]", tx, tz));
                double dx = tx - px, dz = tz - pz;
                double distNm = Math.Sqrt(dx * dx + dz * dz) / 1852.0;
                int hdg = (int)Math.Round((Math.Atan2(dz, dx) * 180.0 / Math.PI + 360.0) % 360.0);
                if (hdg == 0) hdg = 360;
                int roundedNm = Math.Max(1, (int)Math.Round(distNm));
                string mileWord = roundedNm == 1 ? "mile" : "miles";
                string rel = hasHdg ? (" " + DescribeRelativeSector(hdg, playerHdg)) : "";

                EnqueueFighterControlVoice($"{cs}, Fighter Control, ground spotters firing yellow flares near {label}, {roundedNm} {mileWord}{rel}, heading {SpellHeading3(hdg)}.");
            }
            catch { }
        }

        private static void HandleRequestArrivalFlare(string spokenText = null, bool fromWheel = false, bool onTowerChannel = false)
        {
            try
            {
                object solo = GetActivePilot();
                string cs = GetSpokenCallsign(solo);
                object af = ResolveArrivalOrHomeAirfield(solo, spokenText);
                double[] gciFreqs = _chC > 0 ? new double[] { _chC } : GetPlayerActiveVhfFreqs(solo);

                if (onTowerChannel) _lastPilotTowerReqUtc = DateTime.UtcNow;
                else _lastPilotGciReqUtc = DateTime.UtcNow;

                if (af == null)
                {
                    EnqueueFighterControlVoice($"{cs}, Fighter Control, negative, no arrival airfield selected.");
                    return;
                }

                string afName = _afNameField?.GetValue(af) as string ?? "Airfield";
                string afSpoken = NormalizeStationName(afName);

                if (fromWheel)
                    EnqueuePilotVoice("AWACS", $"Fighter Control, {cs}, request homing flare at {afSpoken}.", gciFreqs);

                WriteDcsBanner($"[FLARE_HOMING] {afName}");

                string posCue = "";
                if (TryGetPlayerPos(out double px, out double pz))
                {
                    double distNm = GetDistanceNmToAirfield(af, px, pz);
                    int hdg = GetHeadingToAirfield(af, px, pz);
                    bool hasHdg = TryGetPlayerHeading(solo, out double playerHdg);
                    int roundedNm = Math.Max(1, (int)Math.Round(distNm));
                    string mileWord = roundedNm == 1 ? "mile" : "miles";
                    string rel = hasHdg ? (" " + DescribeRelativeSector(hdg, playerHdg)) : "";
                    posCue = $" Field is {roundedNm} {mileWord}{rel}, heading {SpellHeading3(hdg)}.";
                }

                if (onTowerChannel && !fromWheel)
                    EnqueueTowerVoice($"{afSpoken} Tower", $"{cs}, {afSpoken} Tower, roger, firing yellow homing flares now.{posCue}");
                else
                    EnqueueFighterControlVoice($"{cs}, Fighter Control, roger, {afSpoken} Tower firing yellow homing flares now.{posCue}");
            }
            catch { }
        }

        private static void HandleRequestVectorHome(bool fromWheel = false)
        {
            try
            {
                object solo = GetActivePilot();
                string cs = GetSpokenCallsign(solo);
                double[] gciFreqs = _chC > 0 ? new double[] { _chC } : GetPlayerActiveVhfFreqs(solo);
                _lastPilotGciReqUtc = DateTime.UtcNow;

                if (fromWheel)
                    EnqueuePilotVoice("AWACS", $"Fighter Control, {cs}, request vector home.", gciFreqs);

                object af = ResolveArrivalOrHomeAirfield(solo, null);
                if (af == null || !TryGetPlayerPos(out double px, out double pz))
                {
                    EnqueueFighterControlVoice($"{cs}, Fighter Control, unable to plot vector home, no arrival airfield set.");
                    return;
                }

                string afName = _afNameField?.GetValue(af) as string ?? "Home";
                string afSpoken = NormalizeStationName(afName);
                double distNm = GetDistanceNmToAirfield(af, px, pz);
                int hdg = GetHeadingToAirfield(af, px, pz);
                bool hasHdg = TryGetPlayerHeading(solo, out double playerHdg);
                int roundedNm = Math.Max(1, (int)Math.Round(distNm));
                string mileWord = roundedNm == 1 ? "mile" : "miles";
                string rel = hasHdg ? (" " + DescribeRelativeSector(hdg, playerHdg)) : "";

                string chanHint = "";
                if (distNm <= 10.0)
                {
                    bool useChA = ReferenceEquals(af, _boundHomeAf) && (_boundDestAf == null || ReferenceEquals(_boundDestAf, _boundHomeAf));
                    chanHint = useChA
                        ? $" Switch to Channel A for {afSpoken} Tower when ready."
                        : $" Switch to Channel B for {afSpoken} Tower when ready.";
                }

                EnqueueFighterControlVoice($"{cs}, Fighter Control, steer heading {SpellHeading3(hdg)} for {afSpoken}, {roundedNm} {mileWord}{rel}.{chanHint}");
            }
            catch { }
        }

        private static void EnqueueCrewVoice(string text, bool highPriority = false)
        {
            try
            {
                object solo = GetActivePilot();
                object sayQ = _progSayQueueField?.GetValue(null);
                if (solo == null || sayQ == null || _progCrewTxMethod == null) return;
                object tx = _progCrewTxMethod.Invoke(null, new object[] { solo, text });
                if (tx == null) return;

                // CRITICAL FIX: Program.FreqOf(tx) hardcodes `if (tx.Role == "Crew") return -(double)tx.Unit;`,
                // which causes SpeakLoop to skip TTS & SRS completely!
                // Re-tagging Role to "Ground" while keeping Station = "Crew Chief" and Crew's voice
                // lets SpeakLoop synthesize TTS and transmit cleanly onto the pilot's active VHF channel!
                _txRoleField?.SetValue(tx, "Ground");
                _txStationField?.SetValue(tx, "Crew Chief");
                _txVoiceField?.SetValue(tx, "en_US-bryce-medium");
                _txStressField?.SetValue(tx, false);

                if (_txFreqsField != null)
                {
                    double[] activeFreqs = GetPlayerActiveVhfFreqs(solo);
                    if (activeFreqs.Length > 0)
                        _txFreqsField.SetValue(tx, activeFreqs);
                }
                if (highPriority && _txPrioField != null)
                    _txPrioField.SetValue(tx, 0);

                _warbirdsOwnedTx[tx] = 1;
                MethodInfo addMethod = sayQ.GetType().GetMethod("Add", new Type[] { _txType });
                addMethod?.Invoke(sayQ, new object[] { tx });
            }
            catch { }
        }

        private static readonly object _logPollLock = new();
        private static long _debugLogPos = -1;
        private static DateTime _lastVoiceCmdAt = DateTime.MinValue;
        private static DateTime _suppressSayAgainUntilUtc = DateTime.MinValue;
        private static DateTime _suppressStockReplyUntilUtc = DateTime.MinValue;
        private static DateTime _suppressAwacsReplyUntilUtc = DateTime.MinValue;
        private static double _lastSrsTxFreq = 0.0;

        private static bool IsWingVoiceChannel(double mhz)
        {
            // Restrict voice wingman/flight commands to Channel C (Fighter Control) & Channel D (Flight)
            // so ATC Tower calls on Channel A / B are never hijacked.
            if (mhz <= 0) return true;
            if (_chC > 0 && Math.Abs(mhz - _chC) < 0.02) return true;
            if (_chD > 0 && Math.Abs(mhz - _chD) < 0.02) return true;
            if (Math.Abs(mhz - 130.0) < 0.02) return true;
            if (_chA > 0 && Math.Abs(mhz - _chA) < 0.02) return false;
            if (_chB > 0 && Math.Abs(mhz - _chB) < 0.02) return false;
            return _chC <= 0 && _chD <= 0;
        }

        private static void PollVoiceCrewAndWing(bool wwii)
        {
            if (!wwii) return;
            lock (_logPollLock)
            {
            try
            {
                string dbgPath = Path.Combine(AppContext.BaseDirectory, "atc-debug.txt");
                if (!File.Exists(dbgPath)) return;

                // Skip opening FileStream completely when atc-debug.txt has not grown since last poll
                long curLen = new FileInfo(dbgPath).Length;
                if (_debugLogPos >= 0 && curLen == _debugLogPos) return;

                using FileStream fs = new(dbgPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                if (_debugLogPos < 0 || fs.Length < _debugLogPos)
                {
                    _debugLogPos = fs.Length;
                    return;
                }
                if (fs.Length == _debugLogPos) return;

                fs.Seek(_debugLogPos, SeekOrigin.Begin);
                using StreamReader sr = new(fs);
                string line;
                while ((line = sr.ReadLine()) != null)
                {
                    // Fallback catch for any radial wheel / VR wheel WarbirdsCrew, WarbirdsFlight, WarbirdsDest, WarbirdsAir, or WarbirdsAction selection
                    int wbCrewIdx = line.IndexOf("WarbirdsCrew:", StringComparison.OrdinalIgnoreCase);
                    if (wbCrewIdx >= 0) { DispatchWarbirdsCommand(line.Substring(wbCrewIdx).Trim()); continue; }
                    int wbFltIdx = line.IndexOf("WarbirdsFlight:", StringComparison.OrdinalIgnoreCase);
                    if (wbFltIdx >= 0) { DispatchWarbirdsCommand(line.Substring(wbFltIdx).Trim()); continue; }
                    int wbDestIdx = line.IndexOf("WarbirdsDest:", StringComparison.OrdinalIgnoreCase);
                    if (wbDestIdx >= 0) { DispatchWarbirdsCommand(line.Substring(wbDestIdx).Trim()); continue; }
                    int wbAirIdx = line.IndexOf("WarbirdsAir:", StringComparison.OrdinalIgnoreCase);
                    if (wbAirIdx >= 0) { DispatchWarbirdsCommand(line.Substring(wbAirIdx).Trim()); continue; }
                    int wbGciIdx = line.IndexOf("WarbirdsGci:", StringComparison.OrdinalIgnoreCase);
                    if (wbGciIdx >= 0) { DispatchWarbirdsCommand(line.Substring(wbGciIdx).Trim()); continue; }
                    int wbActIdx = line.IndexOf("WarbirdsAction:", StringComparison.OrdinalIgnoreCase);
                    if (wbActIdx >= 0) { DispatchWarbirdsCommand(line.Substring(wbActIdx).Trim()); continue; }

                    // Track stock DCS-ATC wingman dispatches to prevent double-dispatch (DCS speaks native wingman audio)
                    if (line.IndexOf("[LOG] [DCS] Wingman ", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        _lastStockWingAtUtc = DateTime.UtcNow;
                        continue;
                    }

                    // Track exact SRS transmit frequency for channel-scoped voice commands
                    if (line.Contains("[SRS] Sendung", StringComparison.OrdinalIgnoreCase))
                    {
                        Match fm = Regex.Match(line, @"\bauf\s+(\d+(?:\.\d+)?)", RegexOptions.IgnoreCase);
                        if (fm.Success && double.TryParse(fm.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double txMhz))
                            _lastSrsTxFreq = txMhz;
                    }

                    // Catch Radial Wheel -> General -> Select Airfield ("switch <Airfield>") to lock Channel B
                    int swIdx = line.IndexOf(": switch ", StringComparison.OrdinalIgnoreCase);
                    if (swIdx >= 0)
                    {
                        RememberManualDestByName(line.Substring(swIdx + 9).Trim());
                    }

                    bool isWhisper = line.Contains("[WHISPER]", StringComparison.OrdinalIgnoreCase) &&
                                     !line.Contains("[BLANK_AUDIO]", StringComparison.OrdinalIgnoreCase);
                    bool isAnfrage = line.Contains("[ANFRAGE]", StringComparison.OrdinalIgnoreCase) ||
                                     line.Contains("[ASR]", StringComparison.OrdinalIgnoreCase);
                    if (!isWhisper && !isAnfrage)
                        continue;

                    if ((DateTime.UtcNow - _lastVoiceCmdAt).TotalSeconds < 1.5) continue;

                    // Extract clean spoken text for voice commands
                    string spoken = line;
                    if (isWhisper)
                    {
                        int dIdx = line.IndexOf("): ", StringComparison.Ordinal);
                        if (dIdx >= 0) spoken = line.Substring(dIdx + 3).Trim();
                    }
                    else
                    {
                        int cIdx = line.LastIndexOf(": ", StringComparison.Ordinal);
                        if (cIdx >= 0) spoken = line.Substring(cIdx + 2).Trim();
                    }

                    // Hands-free Channel B arrival voice command ("Channel B Azeville", "Set channel B arrival to Azeville", "Set arrival Funtington")
                    Match destMatch = Regex.Match(spoken,
                        @"\b(?:(?:program|tune|set)\s+)?(?:channel\s+(?:b|bravo|be|bee|two|2)(?:\s+(?:arrival|destination|landing(?:\s+field)?|alternate))?|(?:set\s+)?(?:arrival|destination|landing(?:\s+field)?|alternate))\s+(?:to\s+|at\s+|is\s+|as\s+)?([a-z0-9\-\s']{3,45})",
                        RegexOptions.IgnoreCase);
                    if (destMatch.Success)
                    {
                        string target = destMatch.Groups[1].Value.Trim().TrimEnd('.', ',', '!', '?');
                        if (SetChannelBArrival(target, announce: true))
                        {
                            _lastVoiceCmdAt = DateTime.UtcNow;
                            _suppressSayAgainUntilUtc = DateTime.UtcNow.AddSeconds(3.0);
                            _suppressStockReplyUntilUtc = DateTime.UtcNow.AddSeconds(3.0);
                            continue;
                        }
                    }

                    string low = spoken.ToLowerInvariant();

                    if (low.Contains("cancel emergency"))
                    {
                        _emergencyLockedAf = null;
                        ClearPilotEmergencyState(GetActivePilot(), clearPin: false);
                    }

                    // Mayday / Pan-Pan on ANY channel (A, B, C, or D): auto-lock Channel B to nearest friendly airfield
                    // with 1-line DCS banner cue (Fighter Control / Tower answers directly — no duplicate mid-air Crew Chief voice!)
                    if (Regex.IsMatch(low, @"\b(mayday|pan\s+pan)\b"))
                    {
                        _commsQuiet = false;
                        TriggerMaydayEmergencyRedirect(speakCrew: false);
                    }

                    // Clear Comms / Radio Silence / Resume Comms on ANY channel (including Channel C Fighter Control!)
                    if (Regex.IsMatch(low, @"\b(clear\s+comms|quiet\s+radio|radio\s+silence|radio\s+science|hold\s+(?:all\s+)?calls|silence\s+(?:comms|radio)|stand\s*by\s+(?:comms|radio))\b"))
                    {
                        _lastVoiceCmdAt = DateTime.UtcNow;
                        _suppressSayAgainUntilUtc = DateTime.UtcNow.AddSeconds(3.5);
                        _suppressStockReplyUntilUtc = DateTime.UtcNow.AddSeconds(3.5);
                        _suppressAwacsReplyUntilUtc = DateTime.UtcNow.AddSeconds(3.5);
                        HandleToggleClearComms(fromWheel: false, forceQuiet: true);
                        continue;
                    }
                    if (Regex.IsMatch(low, @"\b(resume\s+comms|comms\s+normal|back\s+on\s+comms|cancel\s+(?:radio\s+)?silence|resume\s+calls)\b"))
                    {
                        _lastVoiceCmdAt = DateTime.UtcNow;
                        _suppressSayAgainUntilUtc = DateTime.UtcNow.AddSeconds(3.5);
                        _suppressStockReplyUntilUtc = DateTime.UtcNow.AddSeconds(3.5);
                        _suppressAwacsReplyUntilUtc = DateTime.UtcNow.AddSeconds(3.5);
                        HandleToggleClearComms(fromWheel: false, forceQuiet: false);
                        continue;
                    }

                    if (Regex.IsMatch(low, @"\bcheck(?:ing)?\s+in\b"))
                        _commsQuiet = false;

                    // On-demand Radio Crystal Reminder ("check crystals", "show crystals", "radio card")
                    if (Regex.IsMatch(low, @"\b(check|show|read)\s+(?:radio\s+)?crystals\b|\bradio\s+card\b"))
                    {
                        _lastVoiceCmdAt = DateTime.UtcNow;
                        _suppressSayAgainUntilUtc = DateTime.UtcNow.AddSeconds(2.5);
                        ShowRadioCrystalsBanner(speak: true);
                        continue;
                    }

                    // Simplified 1944 USAAF Tower voice commands on Tower channels (Ch A / Ch B)
                    bool onTowerChan = !IsWingVoiceChannel(_lastSrsTxFreq) || low.Contains("tower");
                    bool isEmergencyOrGoAround = Regex.IsMatch(low, @"\b(mayday|pan\s+pan|cancel\s+emergency|go(?:ing)?\s+around|take\s*off|taxi|start|engine\s+start|radio\s+check)\b");
                    if (onTowerChan && !isEmergencyOrGoAround)
                    {
                        bool onGround = IsOnGround();
                        if (!onGround && Regex.IsMatch(low, @"\b(clear\s+of\s+(?:the\s+)?(?:traffic|field|pattern|runway)|airborne|leaving\s+(?:your\s+)?frequency|leaving\s+(?:the\s+)?(?:control\s+)?(?:zone|pattern)|runway\s+clear)\b"))
                        {
                            _lastVoiceCmdAt = DateTime.UtcNow;
                            _suppressSayAgainUntilUtc = DateTime.UtcNow.AddSeconds(3.5);
                            _suppressStockReplyUntilUtc = DateTime.UtcNow.AddSeconds(3.5);
                            HandleAirborneRunwayClear();
                            continue;
                        }
                        if (!onGround && Regex.IsMatch(low, @"\b(permission\s+to\s+land|request(?:ing)?\s+(?:to\s+)?land|request(?:ing)?\s+landing|(?:field|runway|airfield|landing|strip|base)\s+in\s+sight|visual\s+(?:on\s+)?(?:the\s+)?(?:field|runway|strip)|coming\s+in\s+(?:for\s+)?(?:final|landing|to\s+land)|straight\s+(?:in|end))\b"))
                        {
                            _lastVoiceCmdAt = DateTime.UtcNow;
                            _suppressSayAgainUntilUtc = DateTime.UtcNow.AddSeconds(3.5);
                            _suppressStockReplyUntilUtc = DateTime.UtcNow.AddSeconds(3.5);
                            HandleRequestPermissionToLand(spoken);
                            continue;
                        }
                        if (!onGround && Regex.IsMatch(low, @"\b(inbound|returning\s+to\s+base|coming\s+home)\b"))
                        {
                            _lastVoiceCmdAt = DateTime.UtcNow;
                            _suppressSayAgainUntilUtc = DateTime.UtcNow.AddSeconds(3.5);
                            _suppressStockReplyUntilUtc = DateTime.UtcNow.AddSeconds(3.5);
                            HandleInboundCheckIn(spoken);
                            continue;
                        }
                        if (onGround && Regex.IsMatch(low, @"\b(clear\s+of\s+(?:the\s+)?(?:runway|active)|off\s+(?:the\s+)?(?:runway|active)|runway\s+clear)\b") && !low.Contains("vacated"))
                        {
                            _lastVoiceCmdAt = DateTime.UtcNow;
                            _suppressSayAgainUntilUtc = DateTime.UtcNow.AddSeconds(3.5);
                            _suppressStockReplyUntilUtc = DateTime.UtcNow.AddSeconds(3.5);
                            HandleGroundRunwayClear();
                            continue;
                        }
                    }

                    // On-demand Fighter Control Target Smoke, Target/Arrival Flares, Vector Home & Ground Target Report
                    bool onGciChan = (_chC > 0 && Math.Abs(_lastSrsTxFreq - _chC) < 0.02) || low.Contains("fighter control");
                    bool isWingmanCall = Regex.IsMatch(low, @"\b(two|2|three|3|four|4|wingman|number\s+(?:two|three|four|2|3|4)|element\s+lead|flight)\b");
                    if (!isWingmanCall && (onGciChan || low.Contains("recon") || low.Contains("rover") || low.Contains("smoke")) &&
                        Regex.IsMatch(low, @"\b(?:pop|drop|mark|request(?:ing)?|need|put)\s+(?:orange\s+|red\s+|target\s+)?smoke\b|\bsmoke\s+(?:on\s+)?(?:the\s+)?target\b|\bmark\s+(?:the\s+)?target\b"))
                    {
                        _lastVoiceCmdAt = DateTime.UtcNow;
                        _suppressSayAgainUntilUtc = DateTime.UtcNow.AddSeconds(3.5);
                        _suppressStockReplyUntilUtc = DateTime.UtcNow.AddSeconds(3.5);
                        _suppressAwacsReplyUntilUtc = DateTime.UtcNow.AddSeconds(3.5);
                        HandleRequestTargetSmoke();
                        continue;
                    }
                    // Request Target Flare ("request target flare", "flare near target", "pop a flare on target")
                    if (!isWingmanCall && (onGciChan || low.Contains("recon") || low.Contains("target")) &&
                        Regex.IsMatch(low, @"\b(?:target\s+flares?|target\s+flairs?|flares?\s+(?:on|near|at|over)\s+(?:the\s+)?target|flairs?\s+(?:on|near|at|over)\s+(?:the\s+)?target|(?:request(?:ing)?|pop|fire|need|send)\s+(?:a\s+)?(?:target\s+)?(?:flares?|flairs?)\s+(?:on|near|at|over)\s+(?:the\s+)?target)\b"))
                    {
                        _lastVoiceCmdAt = DateTime.UtcNow;
                        _suppressSayAgainUntilUtc = DateTime.UtcNow.AddSeconds(3.5);
                        _suppressStockReplyUntilUtc = DateTime.UtcNow.AddSeconds(3.5);
                        _suppressAwacsReplyUntilUtc = DateTime.UtcNow.AddSeconds(3.5);
                        HandleRequestTargetFlare();
                        continue;
                    }
                    // Request Arrival / Homing Flare ("request arrival flare", "request a flare", "homing flare", "flare at Azeville")
                    if (!isWingmanCall &&
                        Regex.IsMatch(low, @"\b(?:(?:request(?:ing)?|pop|fire|need|send(?:\s+up)?)\s+(?:a\s+)?(?:arrival\s+|homing\s+|landing\s+|airfield\s+|field\s+)?(?:flares?|flairs?)|(?:arrival|homing|landing|airfield)\s+(?:flares?|flairs?)|(?:flares?|flairs?)\s+(?:for|at|over)\s+(?:arrival|home|base|[a-z]{3,}))\b"))
                    {
                        _lastVoiceCmdAt = DateTime.UtcNow;
                        _suppressSayAgainUntilUtc = DateTime.UtcNow.AddSeconds(3.5);
                        _suppressStockReplyUntilUtc = DateTime.UtcNow.AddSeconds(3.5);
                        _suppressAwacsReplyUntilUtc = DateTime.UtcNow.AddSeconds(3.5);
                        bool onTwCh = !onGciChan && !IsWingVoiceChannel(_lastSrsTxFreq);
                        HandleRequestArrivalFlare(spoken, fromWheel: false, onTowerChannel: onTwCh);
                        continue;
                    }
                    // Request Vector Home ("request vector home", "vector home", "steer home", "heading to arrival/base")
                    if (!isWingmanCall && (onGciChan || Regex.IsMatch(low, @"\b(?:vector|vectors|steer|heading)\s+(?:home|to\s+(?:base|arrival|home))\b")) &&
                        Regex.IsMatch(low, @"\b(?:(?:request(?:ing)?\s+)?vectors?\s+(?:home|to\s+(?:base|arrival|home))|steer\s+home|heading\s+(?:home|to\s+(?:base|arrival))|directions?\s+home|take\s+me\s+home|navigate\s+home)\b"))
                    {
                        _lastVoiceCmdAt = DateTime.UtcNow;
                        _suppressSayAgainUntilUtc = DateTime.UtcNow.AddSeconds(3.5);
                        _suppressStockReplyUntilUtc = DateTime.UtcNow.AddSeconds(3.5);
                        _suppressAwacsReplyUntilUtc = DateTime.UtcNow.AddSeconds(3.5);
                        HandleRequestVectorHome();
                        continue;
                    }
                    if (onGciChan && !isWingmanCall &&
                        Regex.IsMatch(low, @"\b(ground\s+(?:target|targets|report|picture|movement|forces|intel)|tank\s+movement|enemy\s+(?:tanks?|armor|convoy|vehicles?|flak|artillery|troops?|ships?|ground)|any\s+ground)\b"))
                    {
                        _lastVoiceCmdAt = DateTime.UtcNow;
                        _suppressSayAgainUntilUtc = DateTime.UtcNow.AddSeconds(3.5);
                        _suppressAwacsReplyUntilUtc = DateTime.UtcNow.AddSeconds(3.5);
                        HandleGroundTargetReport();
                        continue;
                    }

                    // Wingman / Flight voice commands — supports Two (1), Three (2), Four (3), and Flight (5)
                    // Works on Channel C (shared 1944 Fighter Control + Flight channel) and Channel D (dedicated Flight)
                    bool onChD = _chD > 0 && Math.Abs(_lastSrsTxFreq - _chD) < 0.02;
                    bool hasTwo   = Regex.IsMatch(low, @"\b(two|2|wingman|number\s+(?:two|2))\b") ||
                                    Regex.IsMatch(low, @"^\s*to\s+(?:engage|attack|rejoin|join|cover|form|return|rtb|finger|echelon|trail|jettison)\b");
                    bool hasThree = Regex.IsMatch(low, @"\b(three|3|number\s+(?:three|3)|element\s+lead)\b");
                    bool hasFour  = Regex.IsMatch(low, @"\b(four|4|number\s+(?:four|4))\b") ||
                                    Regex.IsMatch(low, @"^\s*for\s+(?:engage|attack|rejoin|join|cover|form|return|rtb|finger|echelon|trail|jettison)\b");
                    bool hasFlight = Regex.IsMatch(low, @"\b(flight|all|everyone)\b");
                    bool hasWingAddressee = hasTwo || hasThree || hasFour || hasFlight;
                    if (onChD || (IsWingVoiceChannel(_lastSrsTxFreq) && hasWingAddressee))
                    {
                        string wingMsg = null;
                        bool defaultFlight = false;
                        if (low.Contains("cover me")) wingMsg = "wMsgLeaderCoverMe";
                        else if (low.Contains("rejoin") || low.Contains("join up") || low.Contains("form up")) { wingMsg = "wMsgLeaderJoinUp"; defaultFlight = true; }
                        else if (low.Contains("engage bandit") || low.Contains("attack bandit")) wingMsg = "wMsgLeaderEngageBandits";
                        else if (low.Contains("my target")) wingMsg = "wMsgLeaderEngageMyTarget";
                        else if (low.Contains("ground") || low.Contains("armor") || low.Contains("tank")) wingMsg = "wMsgLeaderEngageGroundTargets";
                        else if (low.Contains("finger four")) { wingMsg = "wMsgLeaderFingerFour"; defaultFlight = true; }
                        else if (low.Contains("echelon")) { wingMsg = "wMsgLeaderEchelonRight"; defaultFlight = true; }
                        else if (low.Contains("trail")) { wingMsg = "wMsgLeaderGoTrail"; defaultFlight = true; }
                        else if (low.Contains("return to base") || low.Contains("go home") || low.Contains("rtb")) { wingMsg = "wMsgLeaderReturnToBase"; defaultFlight = true; }
                        else if (low.Contains("jettison")) wingMsg = "wMsgLeaderJettisonWeapons";

                        if (wingMsg != null)
                        {
                            // DCS radio menu recipient IDs: 1 = Wingman 2, 2 = Wingman 3, 3 = Wingman 4, 5 = Flight
                            string tgt = hasFlight ? "5"
                                       : hasFour   ? "3"
                                       : hasThree  ? "2"
                                       : hasTwo    ? "1"
                                       : (defaultFlight ? "5" : "1");
                            if (_lastSrsTxFreq >= 100.0 && _lastSrsTxFreq <= 400.0)
                                WriteDcsWingFreq(_lastSrsTxFreq);
                            _lastVoiceCmdAt = DateTime.UtcNow;
                            _suppressSayAgainUntilUtc = DateTime.UtcNow.AddSeconds(2.5);
                            _suppressAwacsReplyUntilUtc = DateTime.UtcNow.AddSeconds(2.5);
                            ExecuteWingPayload($"{tgt};{wingMsg}");
                            continue;
                        }
                    }

                    if (!isAnfrage) continue;

                    // Natural Crew Chief voice commands ("Chief, rearm and refuel", "Chief, request repair", etc.)
                    if (low.Contains("chief") || low.Contains("ground crew") || low.Contains("crew chief"))
                    {
                        if (low.Contains("rearm") || low.Contains("refuel") || low.Contains("loadout"))
                        { _lastVoiceCmdAt = DateTime.UtcNow; _suppressSayAgainUntilUtc = DateTime.UtcNow.AddSeconds(2.5); ExecuteCrewAction("rearm"); }
                        else if (low.Contains("repair"))
                        { _lastVoiceCmdAt = DateTime.UtcNow; _suppressSayAgainUntilUtc = DateTime.UtcNow.AddSeconds(2.5); ExecuteCrewAction("repair"); }
                        else if (low.Contains("chock") && (low.Contains("remove") || low.Contains("pull") || low.Contains("clear") || low.Contains("out")))
                        { _lastVoiceCmdAt = DateTime.UtcNow; _suppressSayAgainUntilUtc = DateTime.UtcNow.AddSeconds(2.5); ExecuteCrewAction("chocks_off"); }
                        else if (low.Contains("chock") && (low.Contains("place") || low.Contains("put") || low.Contains("in") || low.Contains("install")))
                        { _lastVoiceCmdAt = DateTime.UtcNow; _suppressSayAgainUntilUtc = DateTime.UtcNow.AddSeconds(2.5); ExecuteCrewAction("chocks_on"); }
                        else if (low.Contains("power") && (low.Contains("on") || low.Contains("connect")))
                        { _lastVoiceCmdAt = DateTime.UtcNow; _suppressSayAgainUntilUtc = DateTime.UtcNow.AddSeconds(2.5); ExecuteCrewAction("power_on"); }
                        else if (low.Contains("power") && (low.Contains("off") || low.Contains("disconnect")))
                        { _lastVoiceCmdAt = DateTime.UtcNow; _suppressSayAgainUntilUtc = DateTime.UtcNow.AddSeconds(2.5); ExecuteCrewAction("power_off"); }
                    }
                }
                _debugLogPos = fs.Position;
            }
            catch { }
            }
        }

        private static readonly HashSet<string> WwiiKneeboardFiles = new(StringComparer.OrdinalIgnoreCase)
        {
            "ATC-1-Radio.png", "ATC-2-Flight.png", "ATC-3-Voice.png"
        };

        private static DateTime _lastKneeboardSyncUtc = DateTime.MinValue;

        private static void SyncKneeboardPages(bool wwii)
        {
            if (!wwii) return;
            // Throttle disk scan to once every 15 seconds (zero 500ms disk polling overhead)
            DateTime now = DateTime.UtcNow;
            if ((now - _lastKneeboardSyncUtc).TotalSeconds < 15.0) return;
            _lastKneeboardSyncUtc = now;
            try
            {
                string srcDir = Path.Combine(AppContext.BaseDirectory, "warbirds-kneeboard");
                if (!Directory.Exists(srcDir)) return;

                string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                string[] kbDirs = new[]
                {
                    Path.Combine(userProfile, "Saved Games", "DCS", "Kneeboard"),
                    Path.Combine(userProfile, "Saved Games", "DCS.openbeta", "Kneeboard")
                };

                foreach (string kbDir in kbDirs)
                {
                    if (!Directory.Exists(kbDir)) continue;

                    // Remove cluttered/modern stock DCS-ATC kneeboard pages (e.g. jumbled Platzrunden, TACAN/VOR, raw freq dumps)
                    foreach (string existing in Directory.GetFiles(kbDir, "ATC-*.png"))
                    {
                        string bn = Path.GetFileName(existing);
                        if (!WwiiKneeboardFiles.Contains(bn))
                        {
                            try { File.Delete(existing); } catch { }
                        }
                    }

                    foreach (string fname in WwiiKneeboardFiles)
                    {
                        string src = Path.Combine(srcDir, fname);
                        string dst = Path.Combine(kbDir, fname);
                        if (!File.Exists(src)) continue;
                        FileInfo sInfo = new(src);
                        if (!File.Exists(dst) || new FileInfo(dst).Length != sInfo.Length)
                        {
                            File.Copy(src, dst, true);
                        }
                    }
                }
            }
            catch { }
        }

        private static void InstallSayQueueInterceptor()
        {
            try
            {
                object sayQueue = _progSayQueueField?.GetValue(null);
                if (sayQueue == null) return;

                FieldInfo colField = sayQueue.GetType().GetField("_collection", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                if (colField == null) return;

                object origCol = colField.GetValue(sayQueue);
                if (origCol == null) return;

                Type wrapperType = typeof(WarbirdsTxCollection<>).MakeGenericType(_txType);
                object wrappedCol = Activator.CreateInstance(wrapperType, origCol);
                colField.SetValue(sayQueue, wrappedCol);
            }
            catch { }
        }

        private static object _origMods = null;
        private static bool _modsPatched = false;

        private static void EnsureDropRoleDisabled()
        {
            if (_progModsField == null) return;
            try
            {
                if (!_modsPatched)
                {
                    _origMods = _progModsField.GetValue(null);
                    _modsPatched = true;
                }
                var cur = _progModsField.GetValue(null) as HashSet<string>;
                if (cur == null)
                {
                    var mods = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
                    {
                        "atc", "awacs", "range", "jtac", "carrier", "center", "crew", "ai",
                        "info", "atis", "redcrown", "flight"
                    };
                    if (_progModulesField?.GetValue(null) is Array modArr)
                    {
                        foreach (object item in modArr)
                        {
                            if (item == null) continue;
                            string k = item.GetType().GetField("Item1")?.GetValue(item) as string;
                            if (!string.IsNullOrEmpty(k) && !string.Equals(k, "tanker", StringComparison.OrdinalIgnoreCase))
                                mods.Add(k.ToLowerInvariant());
                        }
                    }
                    _progModsField.SetValue(null, mods);
                }
                else if (cur.Contains("tanker"))
                {
                    var clone = new HashSet<string>(cur, StringComparer.OrdinalIgnoreCase);
                    clone.Remove("tanker");
                    _progModsField.SetValue(null, clone);
                }
            }
            catch { }
        }

        private static void RestoreModsIfPatched()
        {
            if (!_modsPatched || _progModsField == null) return;
            try
            {
                _progModsField.SetValue(null, _origMods);
                _modsPatched = false;
            }
            catch { }
        }

        private static void DropTx(object tx)
        {
            if (tx == null) return;
            EnsureDropRoleDisabled();
            // In 1944 WWII mode aerial refueling ("Tanker") does not exist; tagging a suppressed Tx
            // with Role="Tanker" makes SpeakLoop skip it cleanly via RoleOn("Tanker")==false
            // (zero log, zero TTS, zero SRS, zero subtitle, zero queue disruption).
            _txRoleField?.SetValue(tx, "Tanker");
        }

        private static void AlignReplyFreqToPlayer(object tx, string role, bool isPilot)
        {
            if (tx == null || isPilot || _txFreqsField == null) return;
            if (!string.Equals(role, "Tower", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(role, "Ground", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(role, "Departure", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(role, "Approach", StringComparison.OrdinalIgnoreCase))
                return;

            try
            {
                if (!(_txFreqsField.GetValue(tx) is double[] freqs) || freqs.Length <= 1) return;
                object solo = GetActivePilot();
                if (solo == null) return;
                double[] active = GetPlayerActiveVhfFreqs(solo);
                if (active.Length == 0) return;

                foreach (double af in active)
                {
                    for (int i = 0; i < freqs.Length; i++)
                    {
                        if (Math.Abs(freqs[i] - af) < 0.015)
                        {
                            if (i > 0)
                            {
                                var reordered = (double[])freqs.Clone();
                                double tmp = reordered[0];
                                reordered[0] = reordered[i];
                                reordered[i] = tmp;
                                _txFreqsField.SetValue(tx, reordered);
                            }
                            return;
                        }
                    }
                }
            }
            catch { }
        }

        private static bool TryInterceptDistantMaydayReply(object tx, string station, string role, string text)
        {
            try
            {
                object solo = GetActivePilot();
                if (solo == null || !TryGetPlayerPos(out double px, out double pz)) return false;

                object nearestAf = FindNearestFriendlyAirfield(out double nearestNm, out int nearestHdg);
                if (nearestAf == null) return false;
                string nearestName = _afNameField?.GetValue(nearestAf) as string ?? "";
                if (string.IsNullOrEmpty(nearestName)) return false;

                IList fields = _progFieldsField?.GetValue(null) as IList;

                // Determine which airfield is actually named in this Mayday reply FIRST (before checking solo.Active,
                // because solo.Active may already have been pinned by a parallel thread while a distant Tower or
                // Fighter Control AWACS still names Heathrow / Funtington!).
                object answeringAf = null;
                if (!string.IsNullOrEmpty(text))
                {
                    Match bm = Regex.Match(text, @"(?:roger|copy(?:\s+your)?)\s+mayday,\s+([A-Za-z0-9'\-\s]+?)\s+bears\b", RegexOptions.IgnoreCase);
                    if (bm.Success)
                        answeringAf = FindFieldByName(fields, bm.Groups[1].Value.Trim());
                }
                if (answeringAf == null && !string.IsNullOrEmpty(station) &&
                    !string.Equals(role, "AWACS", StringComparison.OrdinalIgnoreCase))
                {
                    string stBase = Regex.Replace(station, @"\s+(Tower|Ground|Approach|Departure)$", "", RegexOptions.IgnoreCase).Trim();
                    answeringAf = FindFieldByName(fields, stBase);
                }
                if (answeringAf == null)
                    answeringAf = GetSoloActiveAirfield(solo);

                double answeringNm = answeringAf != null ? GetDistanceNmToAirfield(answeringAf, px, pz) : double.MaxValue;

                // If the answering airfield is ALREADY the nearest (or within 2.5 NM of nearest while <= 6.5 NM away)
                // AND this is NOT an AWACS/Fighter Control handoff mentioning a distant field, let it pass undisturbed!
                bool isAwacs = string.Equals(role, "AWACS", StringComparison.OrdinalIgnoreCase);
                if (!isAwacs && answeringAf != null &&
                    (ReferenceEquals(answeringAf, nearestAf) || (answeringNm <= 6.5 && (answeringNm - nearestNm) <= 2.5)))
                {
                    _emergencyLockedAf = answeringAf;
                    _lastMaydayRedirectAt = DateTime.UtcNow;
                    return false;
                }
                if (isAwacs && answeringAf != null && ReferenceEquals(answeringAf, nearestAf) && nearestNm <= 6.5)
                {
                    _emergencyLockedAf = answeringAf;
                    _lastMaydayRedirectAt = DateTime.UtcNow;
                    return false;
                }

                // Distant airfield (e.g. Heathrow 114 NM or Funtington 63 NM) hijacked the Mayday call!
                // Immediately re-lock Channel B & pin DCS-ATC to the true nearest friendly airfield!
                _lastMaydayRedirectAt = DateTime.UtcNow;
                _emergencyLockedAf = nearestAf;
                _manualDestAf = nearestAf;
                SyncCrystals(true);
                PinPlayerToAirfield(solo, nearestAf);

                string banner = $"[MAYDAY]  Ch B locked to nearest field: {nearestName} ({nearestNm:F1} NM, HDG {nearestHdg:D3}) — Switch to Channel B!";
                WriteDcsBanner(banner);
                try
                {
                    string log = Path.Combine(AppContext.BaseDirectory, "atc-log.txt");
                    File.AppendAllText(log, $"[Warbirds] {banner}\r\n");
                }
                catch { }

                // Extract spoken callsign prefix (e.g. "Mustang one one") from the original reply
                int commaIdx = text.IndexOf(',');
                string cs = commaIdx > 0 && commaIdx < 32 ? text.Substring(0, commaIdx).Trim() : "Flight";
                int roundedNm = Math.Max(1, (int)Math.Round(nearestNm));

                double[] activeFreqs = GetPlayerActiveVhfFreqs(solo);
                bool onB = IsPlayerOnChannelB(solo);
                bool onC = isAwacs || (_chC > 0 && activeFreqs.Length > 0 && Math.Abs(activeFreqs[0] - _chC) < 0.02);

                if (onC)
                {
                    _txStationField?.SetValue(tx, "Fighter Control");
                    _txTextField?.SetValue(tx, $"{cs}, Fighter Control, roger mayday. Nearest field is {nearestName}, {roundedNm} miles, heading {SpellHeading3(nearestHdg)}, orange smoke deployed. Channel B is locked to {nearestName} Tower, switch to Channel B.");
                    if (_chC > 0) _txFreqsField?.SetValue(tx, new double[] { _chC });
                    else if (activeFreqs.Length > 0) _txFreqsField?.SetValue(tx, activeFreqs);
                }
                else if (onB && _chB > 0)
                {
                    _txStationField?.SetValue(tx, $"{nearestName} Tower");
                    _txTextField?.SetValue(tx, $"{cs}, {nearestName} Tower, roger mayday. Field is {roundedNm} miles, heading {SpellHeading3(nearestHdg)}, orange smoke deployed. Channel B is locked to {nearestName} Tower, report inbound or final.");
                    _txFreqsField?.SetValue(tx, new double[] { _chB });
                }
                else
                {
                    _txStationField?.SetValue(tx, $"{nearestName} Tower");
                    _txTextField?.SetValue(tx, $"{cs}, roger mayday. Nearest field is {nearestName}, {roundedNm} miles, heading {SpellHeading3(nearestHdg)}, orange smoke deployed. Channel B is locked to {nearestName} Tower, switch to Channel B.");
                    if (activeFreqs.Length > 0)
                        _txFreqsField?.SetValue(tx, activeFreqs);
                }
                _txStressField?.SetValue(tx, false);
                LockPilotVoice(tx, _txStationField?.GetValue(tx) as string ?? "", isAwacs ? "AWACS" : "Tower", false);
                return true;
            }
            catch (Exception ex)
            {
                try
                {
                    string log = Path.Combine(AppContext.BaseDirectory, "atc-log.txt");
                    File.AppendAllText(log, $"[Warbirds] Mayday intercept error: {ex.Message}\r\n");
                }
                catch { }
                return false;
            }
        }

        private static DateTime _lastAutoGciCallUtc = DateTime.MinValue;
        private static DateTime _lastPilotGciReqUtc = DateTime.MinValue;
        private static DateTime _lastPilotDeclareUtc = DateTime.MinValue;
        private static DateTime _mergedQuietUntilUtc = DateTime.MinValue;

        private static bool ShouldDropVerboseGciCall(string rawText)
        {
            if (string.IsNullOrWhiteSpace(rawText)) return false;
            DateTime now = DateTime.UtcNow;

            // 1. Drop unsolicited modern IFF declare spam ("Fighter Control, trail/middle/lead group, hostile.")
            //    and verbose modern radar track-management chatter ("groups combined", "group split")
            if (Regex.IsMatch(rawText, @"^(?:Overlord|Magic|Darkstar|Wizard|Focus|Fighter\s+Control),\s+(?:lead|middle|trail|north|south|east|west|northeast|northwest|southeast|southwest|single|first|second|third)?\s*(?:group|formation)[^,]*,\s*(?:hostile|bandit|bogey|friendly)\.?\s*$", RegexOptions.IgnoreCase) &&
                (now - _lastPilotDeclareUtc).TotalSeconds > 8.0)
            {
                return true;
            }
            if (Regex.IsMatch(rawText, @"\b(?:groups?\s+combined|group\s+split|formation\s+split)\b", RegexOptions.IgnoreCase))
            {
                return true;
            }

            // 2. Never throttle pilot-requested replies (Check In, Picture, Bogey Dope, Vector, Declare, Check Out, Smoke)
            bool isPilotReply = (now - _lastPilotGciReqUtc).TotalSeconds <= 6.0 ||
                                Regex.IsMatch(rawText, @"\b(radar\s+contact|receiving\s+you|picture|copy\s+checking\s+out|bears\s+|clean|roger\s+mayday|copy\s+mayday|clear\s+comms|resuming\s+normal|orange\s+smoke)\b", RegexOptions.IgnoreCase);
            if (isPilotReply)
            {
                _lastAutoGciCallUtc = now;
                return false;
            }

            // Clear Comms mode: mute all unsolicited Fighter Control alerts until pilot calls again
            if (_commsQuiet)
                return true;

            // When all coastal radars are destroyed, Observer Corps cannot plot distant radar BRAA threats
            if (_wcActive && _wcRadarsTotal > 0 && _wcRadarsAlive == 0)
            {
                Match rdm = Regex.Match(rawText, @"\bBRAA\s+[a-z]+\s+[a-z]+\s+[a-z]+,\s*(\d+)\b", RegexOptions.IgnoreCase);
                if (rdm.Success && int.TryParse(rdm.Groups[1].Value, out int dNm) && dNm > 12)
                    return true;
            }

            // 3. Throttle unsolicited Fighter Control auto-calls (threat / furball / pop-up) so busy battles don't flood Channel C!
            //    In an ongoing close dogfight ("merged" / <= 4 NM), allow the initial callout then quiet repeat dogfight calls for 3 min.
            bool isAutoAlert = Regex.IsMatch(rawText, @"\b(threat|furball|merged|pop[\-\s]?up|new\s+group|new\s+formation)\b", RegexOptions.IgnoreCase);
            if (isAutoAlert)
            {
                // Never fire an unsolicited threat right on top of a manual "Request picture" / recent auto-call
                if ((now - _lastAutoGciCallUtc).TotalSeconds < 20.0)
                    return true;

                bool isMerged = rawText.IndexOf("merged", StringComparison.OrdinalIgnoreCase) >= 0;
                int rangeNm = 999;
                Match rm = Regex.Match(rawText, @"\bBRAA\s+[a-z]+\s+[a-z]+\s+[a-z]+,\s*(\d+)\b", RegexOptions.IgnoreCase);
                if (rm.Success && int.TryParse(rm.Groups[1].Value, out int parsedNm))
                    rangeNm = parsedNm;

                if (isMerged || rangeNm <= 4)
                {
                    if (now < _mergedQuietUntilUtc)
                        return true;
                    _mergedQuietUntilUtc = now.AddSeconds(180);
                    _lastAutoGciCallUtc = now;
                    return false;
                }

                double cooldown = rangeNm <= 8 ? 25.0 : 60.0;
                if ((now - _lastAutoGciCallUtc).TotalSeconds < cooldown)
                    return true;
                _lastAutoGciCallUtc = now;
            }
            return false;
        }

        /// <summary>
        /// Condenses verbose multi-group AWACS broadcasts into crisp, authentic 1944 Fighter Control calls:
        ///  - Removes duplicate check-in "threat ... receiving you, picture ..." repetition
        ///  - Caps multi-group pictures to the nearest 2 priority formations (summarizing distant ones > 45 NM)
        ///  - Strips modern radar aircraft sub-model tags ("FW 190D 9", "Bf 109K 4") -> clean "two bandits" / "single bandit"
        /// </summary>
        private static string TrimFighterControlCall(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return s;

            // 1. Deduplicate merged check-in ("Mustang one one, Fighter Control, threat, ... . receiving you, picture, ...")
            s = Regex.Replace(
                s,
                @"(Fighter Control,)\s*threat,\s*[^.]+\.\s*(receiving you\b)",
                "$1 $2",
                RegexOptions.IgnoreCase);

            // 2. Simplify modern NATO group geometry labels ("3 groups ladder 47" -> "3 formations")
            s = Regex.Replace(s, @"\b(\d+)\s+groups?\s+(?:ladder|wall|box|champagne|azimuth|range)\s+\d+\b", "$1 formations", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"\b(\d+)\s+groups?\b", "$1 formations", RegexOptions.IgnoreCase);

            // 3. Strip hyper-specific aircraft variant model tags that 1944 ground radar could not read off a scope
            s = Regex.Replace(
                s,
                @",?\s*\b(?:bandit|hostile),\s*(two|three|four|five|six|seven|eight|nine|ten|\d+)\s+contacts?(?:,\s*[A-Za-z0-9\- ]{2,22})?(?=[.,]|$)",
                ", $1 bandits",
                RegexOptions.IgnoreCase);
            s = Regex.Replace(
                s,
                @",?\s*\b(?:bandit|hostile),\s*single(?:,\s*[A-Za-z0-9\- ]{2,22})?(?=[.,]|$)",
                ", single bandit",
                RegexOptions.IgnoreCase);

            // 4. Cap multi-formation "picture" walls to the nearest 2 formations (max 1 extra within 45 NM) + clean summary
            if (s.IndexOf("picture,", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                string[] parts = Regex.Split(s, @"(?<=\.)\s+");
                if (parts.Length >= 3)
                {
                    var header = new List<string>();
                    var formSentences = new List<(string Text, int RangeNm, int OrigIdx)>();
                    for (int i = 0; i < parts.Length; i++)
                    {
                        string p = parts[i].Trim();
                        if (string.IsNullOrEmpty(p)) continue;
                        if (Regex.IsMatch(p, @"^(?:Lead|Middle|Trail|North|South|East|West|First|Second|Third|Fourth|Single)\s+formation\b", RegexOptions.IgnoreCase) ||
                            Regex.IsMatch(p, @"^BRAA\b", RegexOptions.IgnoreCase))
                        {
                            int rangeNm = 999;
                            Match rm = Regex.Match(p, @"\bBRAA\s+[a-z]+\s+[a-z]+\s+[a-z]+,\s*(\d+)\b", RegexOptions.IgnoreCase);
                            if (rm.Success) int.TryParse(rm.Groups[1].Value, out rangeNm);
                            formSentences.Add((p, rangeNm, i));
                        }
                        else
                        {
                            header.Add(p);
                        }
                    }

                    if (formSentences.Count > 1)
                    {
                        formSentences.Sort((a, b) => a.RangeNm != b.RangeNm ? a.RangeNm.CompareTo(b.RangeNm) : a.OrigIdx.CompareTo(b.OrigIdx));
                        var kept = new List<string>();
                        int extraCount = 0;
                        foreach (var f in formSentences)
                        {
                            if (kept.Count == 0 || (kept.Count < 2 && f.RangeNm <= 45))
                                kept.Add(f.Text);
                            else
                                extraCount++;
                        }
                        var rebuilt = new List<string>(header);
                        rebuilt.AddRange(kept);
                        if (extraCount == 1)
                            rebuilt.Add("1 additional formation further out.");
                        else if (extraCount > 1)
                            rebuilt.Add($"{extraCount} additional formations further out.");
                        s = string.Join(" ", rebuilt);
                    }
                }
            }

            s = Regex.Replace(s, @"\s{2,}", " ").Trim();
            s = Regex.Replace(s, @",\s*,", ",");
            s = Regex.Replace(s, @"\.{2,}", ".");
            return s;
        }

        public static void TransformTx(object tx)
        {
            if (tx == null || !IsWwii()) return;
            try
            {
                // First let Program.Heard(tx) inspect the original modern text so Pilot.Expect is set properly
                try { _progHeardMethod?.Invoke(null, new object[] { tx }); } catch { }

                string role    = _txRoleProp?.GetValue(tx) as string ?? "";
                bool isPilot   = (_txPilotProp?.GetValue(tx) as bool?) ?? false;
                string station = _txStationField?.GetValue(tx) as string ?? "";
                string text    = _txTextField?.GetValue(tx) as string ?? "";

                if (string.IsNullOrEmpty(text) || role == "Info" || role == "Tanker") return;

                // Keep natural human voice consistency on Crew Chief & Tower/Fighter Control even for Warbirds-owned Tx
                if (_warbirdsOwnedTx.TryRemove(tx, out _))
                {
                    if (!isPilot && string.Equals(station, "Crew Chief", StringComparison.OrdinalIgnoreCase))
                        _txStressField?.SetValue(tx, false);
                    return;
                }
                if (!isPilot && string.Equals(station, "Crew Chief", StringComparison.OrdinalIgnoreCase))
                {
                    _txStressField?.SetValue(tx, false);
                    return;
                }

                // Suppress competing stock Tower/Approach/Ground/AWACS replies right after Warbirds-handled voice commands
                if (!isPilot)
                {
                    bool isAwacs = string.Equals(role, "AWACS", StringComparison.OrdinalIgnoreCase);
                    PollVoiceCrewAndWing(true);
                    if (!isAwacs && DateTime.UtcNow <= _suppressStockReplyUntilUtc)
                    {
                        DropTx(tx);
                        return;
                    }
                    if (isAwacs && DateTime.UtcNow <= _suppressAwacsReplyUntilUtc)
                    {
                        DropTx(tx);
                        return;
                    }
                }

                // Suppress bogus "say again" / "say again your callsign" right after Warbirds-handled voice commands
                if (!isPilot && text.IndexOf("say again", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    PollVoiceCrewAndWing(true);
                    if (DateTime.UtcNow <= _suppressSayAgainUntilUtc)
                    {
                        DropTx(tx);
                        return;
                    }
                }

                // Track pilot Fighter Control requests so pilot-requested Picture / Bogey Dope / Declare are never throttled
                if (isPilot && string.Equals(role, "AWACS", StringComparison.OrdinalIgnoreCase))
                {
                    _lastPilotGciReqUtc = DateTime.UtcNow;
                    if (text.IndexOf("declare", StringComparison.OrdinalIgnoreCase) >= 0)
                        _lastPilotDeclareUtc = DateTime.UtcNow;
                }
                if (isPilot && (string.Equals(role, "Tower", StringComparison.OrdinalIgnoreCase) ||
                                string.Equals(role, "Ground", StringComparison.OrdinalIgnoreCase) ||
                                string.Equals(role, "Approach", StringComparison.OrdinalIgnoreCase) ||
                                string.Equals(role, "Departure", StringComparison.OrdinalIgnoreCase)))
                {
                    _lastPilotTowerReqUtc = DateTime.UtcNow;
                }

                // Clear Comms mode: mute unsolicited Tower / Approach / Departure / Ground traffic & vector chatter
                if (!isPilot && _commsQuiet &&
                    (string.Equals(role, "Tower", StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(role, "Ground", StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(role, "Approach", StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(role, "Departure", StringComparison.OrdinalIgnoreCase)) &&
                    (DateTime.UtcNow - _lastPilotTowerReqUtc).TotalSeconds > 8.0 &&
                    text.IndexOf("mayday", StringComparison.OrdinalIgnoreCase) < 0)
                {
                    DropTx(tx);
                    return;
                }

                // Suppress modern AI wingman "guns." / "guns, guns" firing spam in 1944 WWII dogfights
                // (keeps useful wingman calls: bandit destroyed, good chute, out of ammo, low fuel, defensive)
                if (!isPilot && string.Equals(role, "Flight", StringComparison.OrdinalIgnoreCase) &&
                    Regex.IsMatch(text, @"(?:,\s*guns(?:\s*,?\s*guns)*\.?\s*$|\bguns\s*,?\s*guns\b)", RegexOptions.IgnoreCase))
                {
                    DropTx(tx);
                    return;
                }

                // Suppress modern UHF "on guard" AWACS broadcasts (1944 SCR-522 had no 243.0 Guard receiver!),
                // suppress Fighter Control threat/merged handoffs while landing or on the ground,
                // and filter verbose/redundant modern AWACS IFF & rapid-fire alert spam!
                if (!isPilot && string.Equals(role, "AWACS", StringComparison.OrdinalIgnoreCase))
                {
                    if (text.IndexOf("on guard", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        DropTx(tx);
                        return;
                    }
                    if ((IsOnGround() || IsLandingOrRollout()) &&
                        Regex.IsMatch(text, @"\b(threat|merged|furball|contact\s+(?:overlord|magic|darkstar|fighter\s+control))\b", RegexOptions.IgnoreCase))
                    {
                        DropTx(tx);
                        return;
                    }
                    if (ShouldDropVerboseGciCall(text))
                    {
                        DropTx(tx);
                        return;
                    }
                }

                // Suppress delayed stock Departure AND Approach VFR-exit / CRP vector nags ("fly heading ... to Omaha Beach")
                // once "Clear of Traffic" has been called or Tower phase is Away, plus modern transponder "squawk" calls.
                if (!isPilot && (string.Equals(role, "Departure", StringComparison.OrdinalIgnoreCase) ||
                                 string.Equals(role, "Approach", StringComparison.OrdinalIgnoreCase)))
                {
                    if (string.Equals(role, "Departure", StringComparison.OrdinalIgnoreCase) && DateTime.UtcNow <= _departedUntilUtc)
                    {
                        DropTx(tx);
                        return;
                    }
                    bool awayFromPattern = _departedCalled || string.Equals(GetSoloActivePhaseName(GetActivePilot()), "Away", StringComparison.OrdinalIgnoreCase);
                    if (awayFromPattern && (DateTime.UtcNow - _lastPilotTowerReqUtc).TotalSeconds > 6.0 &&
                        Regex.IsMatch(text, @"\b(fly\s+heading\b.*\bmiles?\s+to\b|proceed\s+(?:direct\s+)?to\b.*\b(?:beach|point|crp)\b|report\s+(?:reaching|passing|over)\b|leaving\s+the\s+control\s+zone)\b", RegexOptions.IgnoreCase))
                    {
                        DropTx(tx);
                        return;
                    }
                    // Suppress unsolicited modern Approach radar vectoring ("turn right heading 250, climb and maintain 2500,
                    // reduce speed to 230, say airspeed, 16 miles to the hold") on 1944 visual WWII strips
                    if (string.Equals(role, "Approach", StringComparison.OrdinalIgnoreCase) &&
                        (DateTime.UtcNow - _lastPilotTowerReqUtc).TotalSeconds > 6.0 &&
                        text.IndexOf("mayday", StringComparison.OrdinalIgnoreCase) < 0 &&
                        Regex.IsMatch(text, @"\b(turn\s+(?:left|right)\s+heading\b|reduce\s+speed\s+to\b|resume\s+normal\s+speed\b|say\s+airspeed\b|verify\s+altitude\b|(?:climb|descend)\s+and\s+maintain\b|\d+\s+miles?\s+to\s+the\s+hold\b|hold\s+(?:at|over|as\s+published)\b)\b", RegexOptions.IgnoreCase))
                    {
                        DropTx(tx);
                        return;
                    }
                    // Drop repetitive radar "traffic no longer a factor" clearances (1944 visual VFR towers keep
                    // runway/final spacing alerts & Inbound pattern traffic, without constant radar clear-of-traffic spam)
                    if (Regex.IsMatch(text, @"\btraffic\s+(?:(?:is\s+)?no\s+longer|not)\s+a\s+factor\b", RegexOptions.IgnoreCase))
                    {
                        DropTx(tx);
                        return;
                    }
                    if (Regex.IsMatch(text, @"\bsquawk\b", RegexOptions.IgnoreCase) &&
                        !Regex.IsMatch(text, @"\b(leaving|cleared|resume|contact|traffic|altitude|maintain)\b", RegexOptions.IgnoreCase))
                    {
                        DropTx(tx);
                        return;
                    }
                }

                // Suppress modern FAA phone-number pilot deviations, MSAW low-altitude alerts, modern radar collision-avoidance
                // Traffic Alerts (which nag every 15s on your own formation wingman!), and conflicting stock landing nags!
                if (!isPilot)
                {
                    if (Regex.IsMatch(text, @"\b(possible\s+pilot\s+deviation|advise\s+ready\s+to\s+copy|advise\s+you\s+at\s+d\s*s\s*n|d\s*s\s*n\s+(?:three|one|two|four|five|six|seven|eight|nine|zero|\d)|low\s+altitude\s+alert|check\s+your\s+altitude\s+immediately|check\s+altitude,\s*(?:climb|descend|pattern\s+altitude)|terrain\s+alert|the\s+m\s*v\s*a\s+in\s+your\s+area|minimum\s+safe\s+altitude\s+in\s+your\s+area)\b", RegexOptions.IgnoreCase) ||
                        Regex.IsMatch(text, @"\btraffic\s+alert\b.*\b(?:advise\s+you\s+(?:turn|climb|descend)|immediately)\b|\btraffic\s+alert,\s*[^,]+,\s*\d+\s+o'?clock\b", RegexOptions.IgnoreCase))
                    {
                        DropTx(tx);
                        return;
                    }
                    if (IsLandingOrRollout() &&
                        Regex.IsMatch(text, @"\b(go\s+around,\s*(?:no\s+landing\s+clearance|you\s+are\s+not\s+cleared\s+to\s+land)|report\s+final|report\s+base|check\s+altitude,\s*pattern\s+altitude)\b", RegexOptions.IgnoreCase))
                    {
                        DropTx(tx);
                        return;
                    }
                }

                // Synchronously intercept distant-field Mayday replies (e.g. Heathrow 114 NM on Fighter Control or Funtington 63 NM)
                // and immediately redirect to the true nearest friendly WWII airfield!
                if (!isPilot && (text.IndexOf("roger mayday", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                 text.IndexOf("copy mayday", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                 text.IndexOf("copy your mayday", StringComparison.OrdinalIgnoreCase) >= 0))
                {
                    if (TryInterceptDistantMaydayReply(tx, station, role, text))
                        return;
                }

                // 1. 1944 USAAF single-station airfield ops: ALL Ground, Departure, and Approach calls belong to <Airfield> Tower
                //    (never flip-flop to modern "Sector Control" during departure or approach!).
                bool isPatternOrFieldCall = true;

                // Transform Station Name to pure 1944 USAAF terminology
                if (!string.IsNullOrEmpty(station))
                {
                    if (station.EndsWith(" Ground", StringComparison.OrdinalIgnoreCase))
                        station = station[..^7] + " Tower";
                    else if (station.EndsWith(" Tower", StringComparison.OrdinalIgnoreCase))
                        station = station[..^6] + " Tower";
                    else if (station.EndsWith(" Departure", StringComparison.OrdinalIgnoreCase))
                        station = station[..^10] + " Tower";
                    else if (station.EndsWith(" Approach", StringComparison.OrdinalIgnoreCase))
                        station = station[..^9] + " Tower";
                    else if (role == "AWACS" && (station == "Overlord" || station == "Magic" || station == "Darkstar" || station == "Wizard" || station == "Focus"))
                        station = "Fighter Control";

                    _txStationField?.SetValue(tx, station);
                }

                // 2. Transform Radio Speech & Subtitle Text to 1944 USAAF phraseology & MPH
                string newText = RewritePhrase1944(text, role, isPilot, isPatternOrFieldCall);
                if (!isPilot && string.Equals(role, "AWACS", StringComparison.OrdinalIgnoreCase))
                {
                    newText = TrimFighterControlCall(newText);
                }
                // Strip redundant self-handoff (e.g. Azeville Tower saying "Contact Azeville Tower.")
                if (!isPilot && !string.IsNullOrEmpty(station) && station.EndsWith(" Tower", StringComparison.OrdinalIgnoreCase))
                {
                    newText = Regex.Replace(newText, @"\s*\bContact\s+" + Regex.Escape(station) + @"\.?", "", RegexOptions.IgnoreCase).Trim();
                }
                if (newText != text)
                {
                    _txTextField?.SetValue(tx, newText);
                }

                // 3. Always transmit ATC replies on the pilot's currently tuned crystal (e.g. Ch B 124.0 when Home == Dest)
                //    and force Fighter Control (AWACS) onto the cockpit's Channel C crystal even right after Settings Save!
                if (string.Equals(role, "AWACS", StringComparison.OrdinalIgnoreCase) && _chC > 0 && _txFreqsField != null)
                {
                    _txFreqsField.SetValue(tx, new double[] { _chC });
                }
                else
                {
                    AlignReplyFreqToPlayer(tx, role, isPilot);
                }

                // 4. Keep natural human Piper speech speed (Tempo 0.85, NOT Stress=true which forces rushed/robotic 0.72 speed!)
                //    Our FfmpegWarbirds.exe wrapper already adds authentic 1944 SCR-522 tube-radio warmth automatically.
                if (!string.Equals(role, "Crew", StringComparison.OrdinalIgnoreCase) &&
                    text.IndexOf("mayday", StringComparison.OrdinalIgnoreCase) < 0)
                {
                    _txStressField?.SetValue(tx, false);
                }

                // 5. Lock Player Pilot voice strictly to PilotVoice (no random pitch shift / voice swap),
                //    and ensure NO ATC controller, Crew Chief, or AI pilot ever uses the player's voice!
                LockPilotVoice(tx, station, role, isPilot);
            }
            catch { }
        }

        // Pure 1944 unshifted native Piper voices for USAAF Towers (British en_GB-alan-medium stays exclusively Fighter Control / GCI)
        private static readonly string[] NonPilotControllerVoices = new[]
        {
            "en_US-ryan-high",
            "en_US-hfc_male-medium",
            "en_US-ryan-medium",
            "en_US-bryce-medium"
        };

        private static readonly string[] FriendlyPilotVoices = new[]
        {
            "en_US-hfc_male-medium",
            "en_US-bryce-medium",
            "en_US-ryan-high",
            "en_US-ryan-medium"
        };

        private static readonly Dictionary<string, bool> _voiceModelExists = new(StringComparer.OrdinalIgnoreCase);

        private static bool HasVoiceModel(string voiceName)
        {
            if (string.IsNullOrWhiteSpace(voiceName)) return false;
            lock (_voiceModelExists)
            {
                if (_voiceModelExists.TryGetValue(voiceName, out bool ok)) return ok;
                string p = Path.Combine(AppContext.BaseDirectory, "models", voiceName + ".onnx");
                ok = File.Exists(p);
                _voiceModelExists[voiceName] = ok;
                return ok;
            }
        }

        private static string PickFirstAvailableVoice(string basePilotVoice, params string[] preferred)
        {
            foreach (string v in preferred)
            {
                if (!string.IsNullOrWhiteSpace(v) &&
                    !v.StartsWith(basePilotVoice, StringComparison.OrdinalIgnoreCase) &&
                    HasVoiceModel(v))
                    return v;
            }
            foreach (string v in NonPilotControllerVoices)
            {
                if (!v.StartsWith(basePilotVoice, StringComparison.OrdinalIgnoreCase) && HasVoiceModel(v))
                    return v;
            }
            return "en_US-ryan-medium";
        }

        private static uint StableStationHash(string s)
        {
            uint h = 2166136261u;
            string norm = NormalizeStationName(s).ToLowerInvariant();
            for (int i = 0; i < norm.Length; i++)
            {
                h ^= norm[i];
                h *= 16777619u;
            }
            return h;
        }

        private static void LockPilotVoice(object tx, string station, string role, bool isPilot)
        {
            if (_txVoiceField == null) return;
            try
            {
                object cfg = _progCfgField?.GetValue(null);
                string cfgPilotVoice = cfg?.GetType().GetProperty("PilotVoice")?.GetValue(cfg) as string ?? "en_US-joe-medium";
                int atIdx = cfgPilotVoice.IndexOf('@');
                string basePilotVoice = (atIdx > 0 ? cfgPilotVoice.Substring(0, atIdx) : cfgPilotVoice).Trim();
                if (string.IsNullOrEmpty(basePilotVoice)) basePilotVoice = "en_US-joe-medium";

                bool isPlayer = false;
                if (isPilot)
                {
                    object solo = GetActivePilot();
                    if (solo != null)
                    {
                        BindingFlags bf = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
                        uint soloId = Convert.ToUInt32(solo.GetType().GetField("Id", bf)?.GetValue(solo) ?? 0u);
                        string soloCs = solo.GetType().GetField("Callsign", bf)?.GetValue(solo) as string ?? "";
                        uint txUnit = _txUnitField != null ? Convert.ToUInt32(_txUnitField.GetValue(tx) ?? 0u) : 0u;
                        if ((soloId != 0 && txUnit == soloId) ||
                            (!string.IsNullOrEmpty(soloCs) && string.Equals(station, soloCs, StringComparison.OrdinalIgnoreCase)))
                        {
                            isPlayer = true;
                        }
                    }
                    else
                    {
                        isPlayer = true;
                    }
                }

                if (isPlayer)
                {
                    // Lock player voice strictly to basePilotVoice (exact consistent pitch every flight)
                    _txVoiceField.SetValue(tx, basePilotVoice);
                }
                else
                {
                    // Guarantee 100% distinct, natural unshifted voices across all 3 ATC stations every single flight:
                    //   - Fighter Control (Channel C / AWACS) -> en_GB-alan-medium (authentic 1944 Allied Fighter Direction / GCI!)
                    //   - Home / Takeoff Tower (Channel A)    -> en_US-ryan-high (USAAF Tower #1)
                    //   - Arrival / Channel B Tower           -> en_US-hfc_male-medium (USAAF Tower #2, smooth natural US male)
                    //   - Crew Chief                          -> en_US-hfc_male-medium
                    string normSt = NormalizeStationName(station ?? "");
                    string normHome = NormalizeStationName(_boundHomeAf != null ? (_afNameField?.GetValue(_boundHomeAf) as string ?? "") : _crystalHomeName);
                    string normDest = NormalizeStationName(_boundDestAf != null ? (_afNameField?.GetValue(_boundDestAf) as string ?? "") : (_manualDestAf != null ? (_afNameField?.GetValue(_manualDestAf) as string ?? "") : _crystalDestName));

                    string chosen;
                    if (string.Equals(role, "AWACS", StringComparison.OrdinalIgnoreCase) ||
                        normSt.IndexOf("Fighter Control", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        chosen = PickFirstAvailableVoice(basePilotVoice, "en_GB-alan-medium", "en_US-ryan-medium", "en_US-bryce-medium");
                    }
                    else if (string.Equals(normSt, "Crew Chief", StringComparison.OrdinalIgnoreCase))
                    {
                        chosen = PickFirstAvailableVoice(basePilotVoice, "en_US-hfc_male-medium", "en_US-ryan-medium", "en_US-bryce-medium");
                    }
                    else if (string.Equals(role, "Flight", StringComparison.OrdinalIgnoreCase))
                    {
                        // Assign distinct natural American pilot voices across friendly flights & wingmen, with Stress disabled
                        _txStressField?.SetValue(tx, false);
                        var usPool = new List<string>();
                        foreach (string v in FriendlyPilotVoices)
                            if (!v.StartsWith(basePilotVoice, StringComparison.OrdinalIgnoreCase) && HasVoiceModel(v))
                                usPool.Add(v);
                        chosen = usPool.Count > 0 ? usPool[(int)(StableStationHash(normSt) % (uint)usPool.Count)] : "en_US-ryan-medium";
                    }
                    else if (!string.IsNullOrEmpty(normHome) && normSt.StartsWith(normHome, StringComparison.OrdinalIgnoreCase))
                    {
                        chosen = PickFirstAvailableVoice(basePilotVoice, "en_US-ryan-high", "en_US-ryan-medium", "en_US-hfc_male-medium", "en_US-bryce-medium");
                    }
                    else if (!string.IsNullOrEmpty(normDest) && normSt.StartsWith(normDest, StringComparison.OrdinalIgnoreCase))
                    {
                        chosen = PickFirstAvailableVoice(basePilotVoice, "en_US-hfc_male-medium", "en_US-ryan-high", "en_US-ryan-medium", "en_US-bryce-medium");
                    }
                    else
                    {
                        var pool = new List<string>();
                        foreach (string v in NonPilotControllerVoices)
                            if (!v.StartsWith(basePilotVoice, StringComparison.OrdinalIgnoreCase) && HasVoiceModel(v))
                                pool.Add(v);
                        if (pool.Count == 0) chosen = "en_US-ryan-medium";
                        else
                        {
                            string key = !string.IsNullOrWhiteSpace(normSt) ? normSt : (role ?? "ATC");
                            chosen = pool[(int)(StableStationHash(key) % (uint)pool.Count)];
                        }
                    }
                    _txVoiceField.SetValue(tx, chosen);
                }
            }
            catch { }
        }

        private static bool IsPatternOrFieldCall(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            return Regex.IsMatch(
                text,
                @"\b(leaving the (?:control )?zone|clear of pattern|inbound|straight in|pattern|runway|initial|downwind|base|final|overhead|altimeter|weather|traffic|go around)\b",
                RegexOptions.IgnoreCase);
        }

        public static string ConvertKnotsToMph(string s)
        {
            if (string.IsNullOrEmpty(s)) return s;

            // 1. Numeric knots -> statute MPH (e.g., "170 knots" -> "196 miles per hour")
            s = Regex.Replace(s, @"\b(\d+)\s*(?:knots|kts)\b", m =>
            {
                if (int.TryParse(m.Groups[1].Value, out int kts))
                {
                    int mph = (int)Math.Round(kts * 1.15078);
                    return $"{mph} miles per hour";
                }
                return m.Value;
            }, RegexOptions.IgnoreCase);

            // 2. Two spoken digits before knots (e.g., "one two knots" -> "14 miles per hour")
            s = Regex.Replace(s, @"\b(zero|one|two|three|tree|four|fower|five|fife|six|seven|eight|nine|niner)\s+(zero|one|two|three|tree|four|fower|five|fife|six|seven|eight|nine|niner)\s+knots\b", m =>
            {
                int d1 = WordToNum[m.Groups[1].Value];
                int d2 = WordToNum[m.Groups[2].Value];
                int kts = d1 * 10 + d2;
                int mph = (int)Math.Round(kts * 1.15078);
                return $"{mph} miles per hour";
            }, RegexOptions.IgnoreCase);

            // 3. Single spoken number before knots (e.g., "four knots" -> "5 miles per hour", "ten knots" -> "12 miles per hour")
            s = Regex.Replace(s, @"\b(zero|one|two|three|tree|four|fower|five|fife|six|seven|eight|nine|niner|ten|eleven|twelve|thirteen|fourteen|fifteen|sixteen|seventeen|eighteen|nineteen|twenty|thirty|forty|fifty)\s+knots\b", m =>
            {
                int kts = WordToNum[m.Groups[1].Value];
                int mph = (int)Math.Round(kts * 1.15078);
                return $"{mph} miles per hour";
            }, RegexOptions.IgnoreCase);

            // 4. Fallback for any remaining "knots" / "kts"
            s = Regex.Replace(s, @"\b(?:knots|kts)\b", "miles per hour", RegexOptions.IgnoreCase);
            return s;
        }

        public static string RewritePhrase1944(string s, string role, bool isPilot, bool? isPatternOverride = null)
        {
            if (string.IsNullOrEmpty(s)) return s;
            bool isPatternOrField = isPatternOverride ?? IsPatternOrFieldCall(s);

            // ATIS / Weather: Strip IFR / instrument sentences, strip QNH/QFE (keep Altimeter inHg), use Pattern Altitude & MPH
            if (role == "ATIS")
            {
                s = Regex.Replace(s, @"Instrument conditions,[^.]*\.\s*", "", RegexOptions.IgnoreCase);
                s = Regex.Replace(s, @"Due to terrain, straight in and instrument approaches[^.]*\.\s*", "", RegexOptions.IgnoreCase);
                s = Regex.Replace(s, @"\bQ[NF][HE]\s+[^,]+,\s*altimeter\b", "Altimeter", RegexOptions.IgnoreCase);
                s = Regex.Replace(s, @"\bQ[NF][HE]\s+[^,]+,\s*", "", RegexOptions.IgnoreCase);
                s = Regex.Replace(s, @"(left|right) hand pattern,\s*(\d+)\s*feet", "$1 hand pattern, pattern altitude $2 feet", RegexOptions.IgnoreCase);
                s = ConvertKnotsToMph(s);
                return s;
            }

            // Station titles inside spoken text:
            // - Ground -> Tower (1944 USAAF airfields handled all ground/field ops through Tower)
            // - Approach / Departure -> Airfield Tower for pattern/inbound/departure, or Control / Sector Control en-route
            s = Regex.Replace(s, @"\b([A-Z][A-Za-z\- ]+?) Ground\b", "$1 Tower");
            s = Regex.Replace(s, @"\b([A-Z][A-Za-z\- ]+?) Departure\b", "$1 Tower");
            if (isPatternOrField)
            {
                s = Regex.Replace(s, @"\b([A-Z][A-Za-z\- ]+?) Approach\b", "$1 Tower");
            }
            else
            {
                string ctrlName = isPilot ? "Control" : "Sector Control";
                s = Regex.Replace(s, @"\b[A-Z][A-Za-z\- ]+? Approach\b", ctrlName);
            }
            if (role == "AWACS")
            {
                s = Regex.Replace(s, @"\b(Overlord|Magic|Darkstar|Wizard|Focus)\b", "Fighter Control", RegexOptions.IgnoreCase);
            }

            if (isPilot)
            {
                // 1944 USAAF Pilot Phraseology
                s = Regex.Replace(s, @"\brequest startup\b", "request permission to start engines", RegexOptions.IgnoreCase);
                s = Regex.Replace(s, @"\brunway vacated, request taxi to parking\b", "clear of the runway, request taxi to parking", RegexOptions.IgnoreCase);
                s = Regex.Replace(s, @"\brequest taxi\b(?! to parking)", "request taxi instructions", RegexOptions.IgnoreCase);
                s = Regex.Replace(s, @"\bready for departure, closed pattern\b", "ready for takeoff, closed pattern", RegexOptions.IgnoreCase);
                s = Regex.Replace(s, @"\bready for departure\b", "ready for takeoff", RegexOptions.IgnoreCase);
                s = Regex.Replace(s, @"\binbound for landing\b", "inbound, request pattern entry", RegexOptions.IgnoreCase);
                s = Regex.Replace(s, @"\binbound for pattern work, touch and go\b", "inbound, request pattern entry for touch and go", RegexOptions.IgnoreCase);
                s = Regex.Replace(s, @"\bleaving the control zone\b", "clear of pattern", RegexOptions.IgnoreCase);
                s = Regex.Replace(s, @"\bleaving the zone\b", "clear of pattern", RegexOptions.IgnoreCase);
                s = Regex.Replace(s, @"\bbase, gear down, touch and go\b", "base leg, gear down and locked, touch and go", RegexOptions.IgnoreCase);
                s = Regex.Replace(s, @"\bbase, gear down\b", "base leg, gear down and locked", RegexOptions.IgnoreCase);
                s = Regex.Replace(s, @"\bfinal, gear down, full stop\b", "final, gear down and locked, full stop", RegexOptions.IgnoreCase);
                s = Regex.Replace(s, @"\brequest picture\b", "request tactical picture", RegexOptions.IgnoreCase);
                s = Regex.Replace(s, @"\bbogey dope\b", "request bandit dope", RegexOptions.IgnoreCase);
                s = Regex.Replace(s, @"\bcommitting\b", "engaging bandit", RegexOptions.IgnoreCase);
                s = Regex.Replace(s, @"\bsplash one\b", "bandit destroyed", RegexOptions.IgnoreCase);
                s = Regex.Replace(s, @"\bwinchester\b", "out of ammunition, returning to base", RegexOptions.IgnoreCase);
                s = Regex.Replace(s, @"\bbingo, R ?T ?B\b", "low fuel, returning to base", RegexOptions.IgnoreCase);
            }
            else
            {
                // 1944 USAAF Controller (Tower / Sector Control / Fighter Control) Phraseology
                bool hasRoger = Regex.IsMatch(s, @"\broger\b", RegexOptions.IgnoreCase);
                if (hasRoger)
                {
                    s = Regex.Replace(s, @"\bradar contact,?\s*", "", RegexOptions.IgnoreCase);
                }
                else
                {
                    s = Regex.Replace(s, @"\bradar contact,\s*", "receiving you, ", RegexOptions.IgnoreCase);
                    s = Regex.Replace(s, @"\bradar contact\b", "receiving you", RegexOptions.IgnoreCase);
                }
                s = Regex.Replace(s, @",\s*identified,\s*(?=\d+\s+miles?)", ", airborne, ", RegexOptions.IgnoreCase);
                s = Regex.Replace(s, @"\bidentified,\s*(?=\d+\s+miles?)", "airborne, ", RegexOptions.IgnoreCase);
                s = Regex.Replace(s, @",\s*identified,", ", roger,", RegexOptions.IgnoreCase);
                s = Regex.Replace(s, @"\bidentified,\s*", "roger, ", RegexOptions.IgnoreCase);
                s = Regex.Replace(s, @"\bradar service terminated,?\s*", "", RegexOptions.IgnoreCase);
                s = Regex.Replace(s, @"\bsquawk\s+(?:V ?F ?R|ident|\d{4}|(?:(?:zero|one|two|three|tree|four|fower|five|fife|six|seven|eight|nine|niner)\s+){3}(?:zero|one|two|three|tree|four|fower|five|fife|six|seven|eight|nine|niner)),?\s*", "", RegexOptions.IgnoreCase);
                s = Regex.Replace(s, @",?\s*\bgood day\.?", ".", RegexOptions.IgnoreCase);
                s = Regex.Replace(s, @"\bThe M V A in your area is\b", "Minimum safe altitude in your area is", RegexOptions.IgnoreCase);
                s = Regex.Replace(s, @"\bQ[NF][HE]\s+[^,]+,\s*", "", RegexOptions.IgnoreCase);
                s = Regex.Replace(s, @"\bfield is I F R, unable VFR departure, advise ready to copy IFR clearance\b", "weather is marginal, visual takeoff at pilot's discretion", RegexOptions.IgnoreCase);
                s = Regex.Replace(s, @"\bnegative, field is I F R[^.]*\.", "maintain visual watch.", RegexOptions.IgnoreCase);
                s = Regex.Replace(s, @"\bInformation\s+[A-Za-z]+\s+is\s+current\.?\s*", "", RegexOptions.IgnoreCase);
                s = Regex.Replace(s, @"\bExpect\s+(?:radar\s+)?vectors\s+to\s+initial\s+runway\b", "Enter pattern via initial runway", RegexOptions.IgnoreCase);
                s = Regex.Replace(s, @"\b(?:radar\s+)?vectors\s+for\s+final\s+approach\b", "steer for final approach", RegexOptions.IgnoreCase);
                s = Regex.Replace(s, @",?\s*\bexpect\s+lower\s+in\s+\d+\s+miles?,?\s*", ", ", RegexOptions.IgnoreCase);
                s = Regex.Replace(s, @"\bvacate\s+the\s+runway\s+when\s+able\b", "clear the runway when able", RegexOptions.IgnoreCase);
                s = Regex.Replace(s, @"\breport\s+vacated\b", "report runway clear", RegexOptions.IgnoreCase);
                s = Regex.Replace(s, @"\bstartup approved\b", "cleared to start engines", RegexOptions.IgnoreCase);
                s = Regex.Replace(s, @"(?<!\bnot\s+)\bcleared (?:for )?takeoff runway\b", "cleared for takeoff, green flare, runway", RegexOptions.IgnoreCase);
                s = Regex.Replace(s, @"(?<!\bnot\s+)\bcleared (?:for )?takeoff\.", "cleared for takeoff, green flare.", RegexOptions.IgnoreCase);
                s = Regex.Replace(s, @"(?<!\bnot\s+)\bcleared to land runway\b", "cleared to land, green flare, runway", RegexOptions.IgnoreCase);
                s = Regex.Replace(s, @"(?<!\bnot\s+)\bcleared to land\.", "cleared to land, green flare.", RegexOptions.IgnoreCase);
                s = Regex.Replace(s, @"(?<!\bnot\s+)\bcleared touch and go runway\b", "cleared touch and go, green flare, runway", RegexOptions.IgnoreCase);
                s = Regex.Replace(s, @"\bcheck gear down\b", "check gear down and locked", RegexOptions.IgnoreCase);
                s = Regex.Replace(s, @"\breport finals\b", "report final", RegexOptions.IgnoreCase);
                s = Regex.Replace(s, @"\bheight\b", "pattern altitude", RegexOptions.IgnoreCase);
                s = Regex.Replace(s, @"(left|right) hand pattern,\s*(\d+)\s*feet", "$1 hand pattern, pattern altitude $2 feet", RegexOptions.IgnoreCase);
                s = Regex.Replace(s, @"(altimeter [^,]+),\s*(\d{3,4})\s*feet,\s*report base", "$1, pattern altitude $2 feet, report base", RegexOptions.IgnoreCase);
                s = Regex.Replace(s, @"\breport initial for overhead break\b", "report initial for the overhead break", RegexOptions.IgnoreCase);
                s = Regex.Replace(s, @"\bpossible pilot deviation\b", "watch your pattern discipline", RegexOptions.IgnoreCase);
                s = Regex.Replace(s, @"\bbogey\b", "bandit", RegexOptions.IgnoreCase);
                s = Regex.Replace(s, @"\bgroup\b", "formation", RegexOptions.IgnoreCase);
            }

            // Convert all knots -> statute miles per hour
            s = ConvertKnotsToMph(s);

            // Clean up any double spaces or stray punctuation left by stripped modern phrases
            s = Regex.Replace(s, @"\s{2,}", " ").Trim();
            s = Regex.Replace(s, @",\s*,", ",");
            s = Regex.Replace(s, @"\.{2,}", ".");

            return s;
        }

        private static void StartBackgroundSync()
        {
            Thread t = new(() =>
            {
                while (true)
                {
                    try { WrapWheelSend(); } catch { }
                    try { SyncWheelAndDelegates(); } catch { }
                    Thread.Sleep(500);
                }
            })
            {
                IsBackground = true,
                Name = "DcsAtcWarbirdsSync"
            };
            t.Start();
        }
    }

    internal sealed class WarbirdsTxCollection<T> : IProducerConsumerCollection<T>
    {
        private readonly IProducerConsumerCollection<T> _inner;

        public WarbirdsTxCollection(IProducerConsumerCollection<T> inner)
        {
            _inner = inner;
        }

        public int Count => _inner.Count;
        public bool IsSynchronized => _inner.IsSynchronized;
        public object SyncRoot => _inner.SyncRoot;

        public void CopyTo(Array array, int index) => _inner.CopyTo(array, index);
        public void CopyTo(T[] array, int index) => _inner.CopyTo(array, index);
        public IEnumerator<T> GetEnumerator() => _inner.GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator() => ((IEnumerable)_inner).GetEnumerator();
        public T[] ToArray() => _inner.ToArray();

        public bool TryAdd(T item) => _inner.TryAdd(item);

        public bool TryTake(out T item)
        {
            if (_inner.TryTake(out item))
            {
                WarbirdsRuntime.TransformTx(item);
                return true;
            }
            return false;
        }
    }
}
