namespace LovePlus.Scenario
{
    public sealed partial class LovePlusLoverScriptProcessState
    {
        //3efbec initializes+2a0;3f445c clears it for an admitted new root.
        //Several VMs can borrow this actual Process; never move it into a save.
        public uint ScriptRandomOverride { get; internal set; } = uint.MaxValue;
    }
}
