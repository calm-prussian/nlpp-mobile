namespace LovePlus.Scenario
{
    public sealed partial class LovePlusLoverDateScriptState
    {
        //3acaac writes the full word;132 sign-extends only its low16 bits.
        public int CurrentBackground => state.current_background;
        public void SetResolvedBackground(int background) { state.current_background = background; }

        public int MainMap => state.main_map;
        public int DiningMap => state.dining_map;
        public void SetDiningMap(uint map) { state.dining_map = unchecked((short)map); } //841 ->3aca94.
        public byte? ContextUmbrella => state.context_umbrella;
        //1005 ->3ad594: each byte is tested for nonzero, not returned raw.
        public uint UmbrellaFlags => (state.pending_4ed != 0 ? 2u : 0u) | (state.pending_4ee != 0 ? 1u : 0u);
        public int UmbrellaDialogue => unchecked((sbyte)state.umbrella_dialogue_50a); //1007 ->3ae140
        public void MarkUmbrellaDialogue() { state.umbrella_dialogue_50a = 1; } //1006 ->3ad578

        //840 ->3ae5e4. This only replaces the signed main map; no stage, history,
        //additional destination or replay guard is involved.
        public void SetRainyMap(uint map) { state.main_map = unchecked((short)map); }

        //867 ->3ad7b8 uses selected45c, even when142/180 read replay baseline458.
        public void StartUmbrella(uint selectedWeather)
        {
            if (selectedWeather == 2 || selectedWeather == 3)
            {
                state.pending_4ed = state.pending_4ee = 1;
                if (state.context_umbrella.HasValue) state.context_umbrella = 1;
            }
            else
            {
                state.pending_4ed = 0;
                state.pending_4ee = state.context_umbrella ?? 1;
            }
        }
    }
}
