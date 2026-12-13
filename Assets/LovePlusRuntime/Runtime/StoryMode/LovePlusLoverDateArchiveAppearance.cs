using System;

namespace LovePlus.Scenario
{
    /// <summary>3af31c records the original active event appearance selectors.
    /// Priority is the physical7a2fec table order; the second flag blocks a row.</summary>
    public static class LovePlusLoverDateArchiveAppearance
    {
        public readonly struct Selection
        {
            public readonly byte Event;
            public readonly uint Type;
            public Selection(byte eventSelector,uint type) { Event=eventSelector;Type=type; }
        }
        private readonly struct Row
        {
            public readonly uint Flag;
            public readonly byte Selector, Type;
            public Row(uint flag,byte selector,byte type) { Flag=flag;Selector=selector;Type=type; }
        }
        private static readonly uint[] Blockers={0,0x04000607,0x04000608,0x04000609,0x04000604,0x04000605,0x04000606};
        private static readonly uint[] Types={3,2,0,3,1,0,2,1,0};
        private static readonly Row[][] Rows=
        {
            new[]{new Row(0x94001ed3,1,1),new Row(0x94001ed4,1,2),new Row(0x94001ed5,1,3),new Row(0x94001ed6,1,1),new Row(0x94001ed7,1,2),new Row(0x94001ed8,1,3),new Row(0x94001ed9,1,1),new Row(0x94001eda,1,2),new Row(0x94001edb,1,3),new Row(0x94001edc,1,1),new Row(0x94001edd,1,2),new Row(0x94001ede,1,3),new Row(0x94001ec7,2,1),new Row(0x94001ec8,2,2),new Row(0x94001ec9,2,3),new Row(0x94001f45,6,1),new Row(0x94001f46,6,2),new Row(0x94001f47,6,3),new Row(0x94001f48,6,1),new Row(0x94001f49,6,2),new Row(0x94001f4a,6,3),new Row(0x94001f4b,6,1),new Row(0x94001f4c,6,2),new Row(0x94001f4d,6,3),new Row(0x94001f4e,6,1),new Row(0x94001f4f,6,2),new Row(0x94001f50,6,3)},
            new[]{new Row(0x8b001ef1,1,1),new Row(0x8b001ef2,1,2),new Row(0x8b001ef3,1,3),new Row(0x8b001ef4,1,1),new Row(0x8b001ef5,1,2),new Row(0x8b001ef6,1,3),new Row(0x8b001ef7,1,1),new Row(0x8b001ef8,1,2),new Row(0x8b001ef9,1,3),new Row(0x8b001efa,1,1),new Row(0x8b001efb,1,2),new Row(0x8b001efc,1,3),new Row(0x8b001edf,2,1),new Row(0x8b001ee2,2,2),new Row(0x8b001ee5,2,3),new Row(0x8b001f63,6,1),new Row(0x8b001f64,6,2),new Row(0x8b001f65,6,3),new Row(0x8b001f66,6,1),new Row(0x8b001f67,6,2),new Row(0x8b001f68,6,3),new Row(0x8b001f69,6,1),new Row(0x8b001f6a,6,2),new Row(0x8b001f6b,6,3),new Row(0x8b001f6c,6,1),new Row(0x8b001f6d,6,2),new Row(0x8b001f6e,6,3)},
            new[]{new Row(0x81001ed9,1,1),new Row(0x81001eda,1,2),new Row(0x81001edb,1,3),new Row(0x81001edc,1,1),new Row(0x81001edd,1,2),new Row(0x81001ede,1,3),new Row(0x81001edf,1,1),new Row(0x81001ee0,1,2),new Row(0x81001ee1,1,3),new Row(0x81001ee2,1,1),new Row(0x81001ee3,1,2),new Row(0x81001ee4,1,3),new Row(0x81001ec7,2,1),new Row(0x81001eca,2,2),new Row(0x81001ecd,2,3),new Row(0x81001f44,6,1),new Row(0x81001f45,6,2),new Row(0x81001f46,6,3),new Row(0x81001f47,6,1),new Row(0x81001f48,6,2),new Row(0x81001f49,6,3),new Row(0x81001f4a,6,1),new Row(0x81001f4b,6,2),new Row(0x81001f4c,6,3),new Row(0x81001f4d,6,1),new Row(0x81001f4e,6,2),new Row(0x81001f4f,6,3)},
        };

        public static Selection Resolve(uint girl,ScenarioGameState state)
        {
            if(state==null)throw new ArgumentNullException(nameof(state));
            if(girl>=3)return new Selection(0,0);
            foreach(var row in Rows[girl])
                if(state.ReadBitFlag(row.Flag)!=0 && state.ReadBitFlag(Blockers[row.Selector])==0)
                    return new Selection(row.Selector,Types[girl*3+row.Type-1]);
            return new Selection(0,Types[girl*3]);
        }
    }
}
