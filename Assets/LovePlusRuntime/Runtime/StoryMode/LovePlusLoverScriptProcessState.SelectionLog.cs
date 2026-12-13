namespace LovePlus.Scenario
{
    public sealed partial class LovePlusLoverScriptProcessState
    {
        //3efbec constructor and3f4180 admitted root initialize315 to1.
        //This is RAM Process state, never a native-value/save dictionary key.
        public bool SelectionLoggingEnabled { get; private set; } = true;
        public bool ArchiveSelectionReadEnabled { get; private set; }
        internal void SetSelectionLogging(bool enabled) => SelectionLoggingEnabled = enabled;
        internal void SetArchiveSelectionReadEnabled(bool enabled) => ArchiveSelectionReadEnabled = enabled;
        internal void ResetSelectionLogRoot()
        {
            SelectionLoggingEnabled = true;
            ArchiveSelectionReadEnabled = HasArchiveReader;
        }
    }
}
