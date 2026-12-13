namespace LovePlus.Scenario
{
    public sealed partial class LovePlusLoverDateScriptState
    {
        //3add58: Date+441..443, distinct from public indexed date flags.
        public void RecordGiftReaction(uint reaction)
        {
            if (reaction >= 3) return;
            state.flags[34] = 1;
            state.flags[35] = (byte)(reaction & 1);
            state.flags[36] = (byte)((reaction & 2) >> 1);
        }

        public bool TryReadGiftReaction(out uint reaction)
        {
            reaction = (uint)(state.flags[35] | (state.flags[36] != 0 ? 2 : 0));
            return state.flags[34] != 0;
        }
    }
}
