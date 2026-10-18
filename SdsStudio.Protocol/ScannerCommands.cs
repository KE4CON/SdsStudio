namespace SdsStudio.Protocol;

/// <summary>
/// Command codes and fixed keywords of the Uniden "SDS100 SDS200 Remote Command Specification"
/// v1.02 (2023-12-22), "Command List" sheet. Every wire keyword used by <see cref="ScannerClient"/>
/// lives here (CLAUDE.md: no magic command strings).
/// </summary>
public static class ScannerCommands
{
    // ---- Command list (spec numbering 1-30) ------------------------------------------------
    public const string Model = "MDL";                  //  1 Get Model Info
    public const string Version = "VER";                //  2 Get Firmware Version
    public const string Key = "KEY";                    //  3 Push KEY
    public const string QuickSearchHold = "QSH";        //  4 Go to quick search hold mode
    public const string Status = "STS";                 //  5 Get Current Status
    public const string JumpNumberTag = "JNT";          //  6 Jump Number tag
    public const string Next = "NXT";                   //  7 Next
    public const string Previous = "PRV";               //  8 Previous
    public const string FavoritesQuickKeys = "FQK";     //  9 Get/Set Favorites List Quick Keys Status
    public const string SystemQuickKeys = "SQK";        // 10 Get/Set System Quick Keys Status
    public const string DepartmentQuickKeys = "DQK";    // 11 Get/Set Department Quick Keys Status
    public const string PushScannerInfo = "PSI";        // 12 Push Scanner Information
    public const string GetScannerInfo = "GSI";         // 13 Get Scanner Information
    public const string GetList = "GLT";                // 14 Get xxx list
    public const string Hold = "HLD";                   // 15 Hold
    public const string Avoid = "AVD";                  // 16 Set Avoid Option
    public const string ServiceTypes = "SVC";           // 17 Get/Set Service Type Settings
    public const string JumpMode = "JPM";               // 18 Jump Mode
    public const string DateAndTime = "DTM";             // 19 Get/Set Date and Time
    public const string LocationRange = "LCR";          // 20 Get/Set Location and range
    public const string AnalyzeStart = "AST";           // 21 Analize Start
    public const string AnalyzePauseResume = "APR";     // 22 Analize Pauze/Resume
    public const string UserRecordControl = "URC";      // 23 User Record Control
    public const string Menu = "MNU";                   // 24 Menu Mode command
    public const string MenuStatusInfo = "MSI";         // 25 Menu Status Info
    public const string MenuSetValue = "MSV";           // 26 Menu Set Value
    public const string MenuStructureBack = "MSB";      // 27 Menu Structure Back
    public const string GetWaterfallStatus = "GST";     // 28 Get scanner status (for WF)
    public const string PushWaterfallFft = "PWF";       // 29 Push Waterfall FFT Information
    public const string GetWaterfallFft = "GWF";        // 30 GetWaterfall FFT Information

    // ---- Reply keywords ---------------------------------------------------------------------
    /// <summary>Whole reply for an unknown command.</summary>
    public const string Error = "ERR";
    /// <summary>First field of a successful set/action reply, e.g. "JPM,OK".</summary>
    public const string Ok = "OK";
    /// <summary>First field when the command is refused in the current mode, e.g. "JPM,NG".</summary>
    public const string NotGood = "NG";
    /// <summary>First field of an XML reply ("GSI,&lt;XML&gt;,").</summary>
    public const string XmlMarker = "<XML>";

    /// <summary>Command line terminator ("[\r]" in the spec).</summary>
    public const string Terminator = "\r";
    public const char FieldSeparator = ',';

    /// <summary>PSI interval argument that stops pushes (the argument format itself is undocumented — see CLAUDE.md).</summary>
    public const int PsiStopInterval = 0;

    /// <summary>JPM,SCN_MODE channel index 0xFFFFFFFF: "scanner start to scan from top channel".</summary>
    public const uint ScanFromTopIndex = 0xFFFFFFFF;

    /// <summary>[JUMP_MODE] values of JPM.</summary>
    public static class JumpModes
    {
        public const string Scan = "SCN_MODE", CustomSearch = "CTM_MODE", QuickSearchHold = "QSH_MODE",
            CloseCall = "CC_MODE", Weather = "WX_MODE", ToneOut = "FTO_MODE", Waterfall = "WF_MODE",
            InnerRecord = "IREC_MODE", UserRecord = "UREC_MODE", TrunkDiscovery = "TDIS_MODE",
            ConventionalDiscovery = "CDIS_MODE";

        /// <summary>
        /// Value sent for an [INDEX] the spec marks "Reserve" (CTM/QSH/CC/FTO/WF/IREC modes).
        /// The spec does not say what to send for a reserved field; "0" is an assumption
        /// (unverified on hardware).
        /// </summary>
        public const string ReservedIndex = "0";
    }

    /// <summary>Analyze modes for AST / APR ("Analize Command" sheet).</summary>
    public static class AnalyzeModes
    {
        public const string CurrentActivity = "CURRENT_ACTIVITY", LcnMonitor = "LCN_MONITOR",
            ActivityLog = "ACTIVITY_LOG", LcnFinder = "LCN_FINDER", BandScope = "BAND_SCOPE",
            RawDataOutput = "RAW_DATA_OUTPUT", SystemStatus = "SYSTEM_STATUS", RfPowerPlot = "RF_POWER_PLOT";
    }

    /// <summary>On/Off argument values as the spec defines them for AST,RAW_DATA_OUTPUT ("1=On", "0=Off").</summary>
    public static class Switch
    {
        public const string On = "1", Off = "0";
    }

    /// <summary>Splits a command line into its 3-letter code (upper-case) — used for reply matching.</summary>
    public static string CodeOf(string command) => command.Split(FieldSeparator)[0].Trim().ToUpperInvariant();

    /// <summary>Joins a code and its parameters with commas (no terminator).</summary>
    public static string Build(string code, params string[] fields) =>
        fields.Length == 0 ? code : code + FieldSeparator + string.Join(FieldSeparator, fields);
}
