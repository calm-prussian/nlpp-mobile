using System;

namespace LovePlus.Scenario
{
    /// <summary>Ordinary live ScriptProcess archive gates. This is neither a
    /// Date record stream nor a recorder for arbitrary nested script calls.</summary>
    public sealed class LovePlusLoverEventArchiveWriter
    {
        private readonly LovePlusLoverDateArchive archive;
        private readonly Func<bool> processChoiceLogging;
        private bool recordedAppearance, skipAppearance, selectLogEnabled;

        public LovePlusLoverEventArchiveWriter(LovePlusLoverDateArchive archive, Func<bool> processChoiceLogging = null)
        { this.archive = archive; this.processChoiceLogging = processChoiceLogging; }

        public void Start(ulong token, uint weather, uint lighting, uint? wind = null)
        {
            recordedAppearance = skipAppearance = false; selectLogEnabled = true;
            archive?.WriteCurrentToken(token);
            archive?.WriteCurrentEnvironment(weather, lighting, wind);
        }

        //Native43, mode12: original+30e suppresses exactly the next live33.
        public void Coordinate(uint mode) { if ((mode & 255) == 12) skipAppearance = true; }

        public void Show(byte[] descriptor)
        {
            if (archive == null) return;
            if (skipAppearance) { skipAppearance = false; return; }
            if (recordedAppearance && archive.AppendEvent() == ushort.MaxValue) return;
            archive.WriteCurrentAppearance(descriptor);
            recordedAppearance = true;
        }

        //3f0764 appends even a zero token. It does not clear+311 or record
        //another environment; the next33 can append a separate descriptor node.
        public void AppendSelectedToken(ulong token)
        {
            if (archive != null && archive.AppendEvent() != ushort.MaxValue) archive.WriteCurrentToken(token);
        }

        //3ea804 appends only for an accepted effective weather. It preserves
        //the appearance gate; the environment belongs to the new current node.
        public void ChangeWeather(uint weather, uint lighting, uint? wind = null)
        {
            if (weather <= 3 && archive != null && archive.AppendEvent() != ushort.MaxValue)
                archive.WriteCurrentEnvironment(weather, lighting, wind);
        }

        public void SetChoiceLogging(int argumentCount, uint last)
        { if (argumentCount == 1) selectLogEnabled = last == 1; }

        //3e9af0 records completed scene-data selections and the electronics
        //menu that enters the same Process state5 through native1.
        public void RecordChoice(uint value)
        { if (processChoiceLogging?.Invoke() ?? selectLogEnabled) archive?.AppendWord(unchecked((ushort)value)); }

        //00404964 is independent of315. Native query values occupy two
        //successive words, including during disabled choice logging.
        public void RecordQuery(uint native, uint value)
        {
            if (!LovePlusLoverEventArchiveQueries.Records(native)) return;
            archive?.AppendWord(unchecked((ushort)value));
            archive?.AppendWord(unchecked((ushort)(value >> 16)));
        }
    }
}
