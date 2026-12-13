using System;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusLoverScriptProcessState
    {
        private bool homeActionMapCopied;
        public short? HomeActionMapId { get; private set; }

        //3f46d8 copies the actual Home Context once at the scene boundary.
        //Missing portable fields must not masquerade as a fresh constructor.
        public void CopyHomeActionMap(short? value)
        {
            if (homeActionMapCopied)
                throw new InvalidOperationException("The process Home map was already copied.");
            HomeActionMapId = value;
            homeActionMapCopied = true;
        }

        //Install after scene adapters, which can supply their own921. Other
        //Date/Quiz processes keep their independently managed context source.
        public void ConfigureHomeActionMapQuery(NativeCommandRegistry commands)
        {
            if (commands == null) throw new ArgumentNullException(nameof(commands));
            if (!homeActionMapCopied)
                throw new InvalidOperationException("The actual Home map has not been copied.");
            commands.Register(921, c =>
            {
                if (!ReferenceEquals(c.Runtime.LoverScriptProcess, this))
                    throw new InvalidOperationException("The Home map query belongs to a different process.");
                if (!HomeActionMapId.HasValue)
                    throw new NotSupportedException("Original Home Context map is unavailable in this process.");
                //401a3c LDRSH; all arguments are ignored by the native case.
                return ScenarioCommandResult.Completed(unchecked((uint)(int)HomeActionMapId.Value));
            }, replace: true);
        }
    }
}
