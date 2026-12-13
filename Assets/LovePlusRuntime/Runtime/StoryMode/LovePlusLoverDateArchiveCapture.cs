using System;

namespace LovePlus.Scenario
{
    /// <summary>Live production inputs for3acc68. Construct at Date entry,
    /// retaining the initial Fashion descriptor and weather across later VMs.</summary>
    public sealed class LovePlusLoverDateArchiveCapture
    {
        private readonly LovePlusLoverDateSession session;
        private readonly byte[] initialDescriptor;
        private readonly uint initialWeather;
        private readonly uint initialWind;
        private readonly byte clockMode;
        private readonly ushort[] parameters=new ushort[8];
        private readonly LovePlusLoverDateArchiveAppearance.Selection appearance;
        private byte[] qualifications;
        private bool stored;
        public bool HasPublishedDailySummary { get; private set; }
        private readonly LovePlusLoverDiaryArchive diary;
        private readonly LovePlusLoverDiaryDay diaryDay;
        private readonly LovePlusLoverDateArchive dailyArchive;
        private readonly LovePlusLoverArchiveSummaryState.Entry dailySummary;
        private readonly ushort dailyRoot = ushort.MaxValue;
        public bool HasDailyArchive => dailyArchive != null;
        public LovePlusLoverDiaryArchive CompletedDiary => stored && diary != null ? diary.Copy() : null;
        public bool BelongsTo(LovePlusLoverDateSession owner)=>ReferenceEquals(session,owner);

        public LovePlusLoverDateArchiveCapture(LovePlusLoverDateSession session,
            byte[] entryFashionDescriptor,byte contextClockMode,byte[] originalQualifications,
            LovePlusLoverDiaryArchive entryDiary = null, LovePlusLoverDiaryContextSnapshot entryContext = null,
            ulong? summaryClock = null, ulong? summaryObservedClock = null)
        {
            this.session=session ?? throw new ArgumentNullException(nameof(session));
            if(entryFashionDescriptor?.Length!=0x3c)throw new ArgumentException("Initial41d7ac Fashion descriptor required.");
            if(session.Date.IsReplay)throw new NotSupportedException("Only fresh live ordinary dates are captured.");
            initialDescriptor=(byte[])entryFashionDescriptor.Clone();clockMode=contextClockMode;
            initialWeather=session.State.NativeWeather.date?.selected ??
                throw new InvalidOperationException("Original initial Date weather is unavailable.");
            initialWind = session.State.NativeWeather.wind;
            appearance=LovePlusLoverDateArchiveAppearance.Resolve((uint)session.Progression.LoverMode.GirlId,session.State);
            ObserveQualifications(originalQualifications);
            if (entryDiary?.Current != null && entryDiary.Current.Date == session.Entry.ExecutedAt.Date &&
                entryDiary.Current.TryGetArchiveOwners(out _, out _, out var indices))
            {
                if (entryContext == null || !summaryClock.HasValue || !summaryObservedClock.HasValue)
                    throw new ArgumentException("The actual Date-entry Diary context and both original clocks are required.");
                diary = entryDiary.Copy();
                diaryDay = diary.RequireCurrent(session.Entry.ExecutedAt);
                //4b7ae4 updates Day+10 without writing Day+c's flags.
                diaryDay.ObserveRecordingClock(summaryObservedClock.Value);
                if (!diaryDay.TryGetArchiveOwners(out _, out var pools, out _))
                    throw new InvalidOperationException("The isolated daily archive is unavailable.");
                dailyArchive = pools;
                //3aa040 reserves the actual independent root before the first
                //Date VM.3aa170 publishes its summary only after the return.
                dailyRoot = indices.Length >= 18 ? ushort.MaxValue : dailyArchive.BeginRecord();
                if (dailyRoot != ushort.MaxValue) dailySummary = LovePlusLoverArchiveSummaryState.CreateCaptured(summaryClock.Value,
                    summaryObservedClock.Value, 1, dailyRoot, 0, entryContext);
            }
        }

        //Unknown historical inputs remain null. A verified producer may supply
        //them later, but absent qualification evidence cannot become ten zeros.
        public void ObserveQualifications(byte[] value)
        {
            if(value!=null && value.Length!=10)throw new ArgumentException("Ten original eligibility bytes required.");
            qualifications=value==null ? null : (byte[])value.Clone();
        }

        public void Configure(NativeCommandRegistry commands)
        {
            if(commands==null)throw new ArgumentNullException(nameof(commands));
            ConfigureSnapshotQueries(commands, true, appearance.Event, qualifications);
            ConfigureEventPersonalityQuery(commands, true, appearance.Event, appearance.Type);
            ConfigureTransientDateCommands(commands, session.Date, new LovePlusLoverStatisticsState(session.State),
                ReadParameter, WriteParameter);
        }

        // These are Date+32e/flags and ScriptProcess+90, independent of whether
        // the parent Home owns an ordinary Diary capture (Skip has no Diary).
        public static void ConfigureTransientDateCommands(NativeCommandRegistry commands,
            LovePlusLoverDateScriptState date, LovePlusLoverStatisticsState statistics,
            Func<uint,ushort> readParameter, Action<uint,ushort> writeParameter)
        {
            if (statistics == null) throw new ArgumentNullException(nameof(statistics));
            ConfigureReplayFields(commands, date, readParameter, writeParameter);
            //ScriptProcess+90 is the original499c04 Date statistics owner.
            statistics.ConfigurePlayerRoomCommands(commands,
                date.IsReplay, () => readParameter(4), value => writeParameter(4, value));
        }

        internal static void ConfigureReplayFields(NativeCommandRegistry commands,
            LovePlusLoverDateScriptState date, Func<uint,ushort> readParameter, Action<uint,ushort> writeParameter)
        {
            if (commands == null || date == null || readParameter == null || writeParameter == null)
                throw new ArgumentNullException();
            commands.Register(1027,c=>
            {
                date.SetArchiveFlag(Argument(c,0),Argument(c,1)!=0);
                return ScenarioCommandResult.Completed((uint)c.Arguments.Count);
            },replace:true);
            commands.Register(1028,c=>ScenarioCommandResult.Completed(unchecked((uint)
                date.GetArchiveFlag(Argument(c,0)))),replace:true);
            commands.Register(1029,c=>ScenarioCommandResult.Completed(readParameter(Argument(c,0))),replace:true);
            commands.Register(1030,c=>
            {
                writeParameter(Argument(c,0),unchecked((ushort)Argument(c,1)));
                return ScenarioCommandResult.Completed((uint)c.Arguments.Count);
            },replace:true);
        }

        internal static ScenarioCommandResult CompleteAbsentCommand(NativeCommandContext context) =>
            ScenarioCommandResult.Completed((uint)context.Arguments.Count);

        public static void ConfigureSnapshotQueries(NativeCommandRegistry commands, bool datePresent,
            byte eventSelector, byte[] capturedQualifications)
        {
            commands.Register(992, c => ScenarioCommandResult.Completed(
                c.Arguments.Count >= 1 && datePresent ? eventSelector : 0u), replace: true);
            commands.Register(994, c =>
            {
                if (c.Arguments.Count < 1 || !datePresent) return ScenarioCommandResult.Completed(0);
                var index = c.RequireLastArgument() & 255;
                if (index >= 10) return ScenarioCommandResult.Completed(0);
                if (capturedQualifications == null || capturedQualifications.Length != 10)
                    throw new InvalidOperationException("Original Date qualification snapshot is unavailable.");
                return ScenarioCommandResult.Completed(unchecked((uint)(sbyte)capturedQualifications[index]));
            }, replace: true);
        }

        public static uint EventPersonality(uint girl, byte requestedEvent, bool datePresent,
            byte eventSelector, uint capturedType)
        {
            if (girl >= 3) return 0;
            var type = datePresent && requestedEvent == eventSelector && capturedType < 4 && capturedType != girl + 1
                ? capturedType : (girl == 2 ? 2u : 3u);
            // Original7b943f signed bytes; negative entries map to1.
            var values = new byte[] { 3, 1, 2, 1, 3, 2, 1, 1, 3, 2, 1, 1 };
            return values[girl * 4 + type];
        }
        public static void ConfigureEventPersonalityQuery(NativeCommandRegistry commands, bool datePresent,
            byte eventSelector, uint capturedType)
            => commands.Register(993, c => ScenarioCommandResult.Completed(c.Arguments.Count < 2 ? 1u :
                EventPersonality(c.RequireLastArgument(), unchecked((byte)c.RequireArgument(c.Arguments.Count - 2)),
                    datePresent, eventSelector, capturedType)), replace: true);

        public ushort ReadParameter(uint index)=>index<8 ? parameters[index] : (ushort)0;
        public void WriteParameter(uint index,ushort value){if(index<8)parameters[index]=value;}

        public bool TryStoreReturn(int[] selectedGrades,int[] biorhythm,out ushort firstEvent,out string unavailable)
        {
            firstEvent=ushort.MaxValue;unavailable=null;
            if(stored)throw new InvalidOperationException("Date archive has already been stored.");
            if(!session.AtReturnBoundary)throw new InvalidOperationException("Date VM has not reached its return boundary.");
            if(qualifications==null){unavailable="Original Date eligibility history is unavailable.";return false;}
            var archive = dailyArchive;
            if(archive == null && !LovePlusLoverDateArchiveStore.TryRead(session.State,out archive))
            {unavailable="Original archive owner is unavailable in this save.";return false;}
            var source=BuildSource(selectedGrades,biorhythm);
            firstEvent=dailyArchive != null ? dailyRoot : archive.BeginRecord();
            if(firstEvent==ushort.MaxValue && dailyArchive == null){unavailable="Original archive event pool is full.";return false;}
            archive.WriteDate(source.Date, source.Context, session.Date.ReadRecordedWind(), initialWind);
            if (dailyArchive != null)
            {
                //4b60e4/4b780c mark the completed scene before3aa170.
                if (dailySummary != null) dailySummary.flags |= 1u << 25;
                HasPublishedDailySummary = dailySummary != null && diaryDay.TryCommitCapturedSummary(dailySummary, archive, out _);
                //3acc68 runs even when Begin failed.3aa170 may also decline
                //the summary after the actual typed writer has run.
                if (!HasPublishedDailySummary) diaryDay.PublishUnindexedEventArchive(archive);
            }
            else LovePlusLoverDateArchiveStore.Store(session.State,archive);
            stored=true;return true;
        }

        public sealed class Source
        {
            public byte[] Date,Context;
        }

        public Source BuildSource(int[] selectedGrades,int[] biorhythm)
        {
            if(selectedGrades?.Length!=4 || biorhythm?.Length!=4)
                throw new ArgumentException("The four captured ability and biorhythm grades are required.");
            if(qualifications==null)throw new InvalidOperationException("Original Date eligibility history is unavailable.");
            var script=session.Date.CaptureSnapshot();
            if(script.event_recording==null || !script.event_recording.known || script.choice_replay?.choices?.Length!=16 ||
                !script.carried_present_484.HasValue || !script.context_umbrella.HasValue)
                throw new InvalidOperationException("Date archive recording owners are unavailable.");
            var d=new byte[0x50a];var c=new byte[0x70];
            //Only writer-read fields are materialized; pointer bytes are not part
            //of the portable protocol. All live values come from their owners.
            d[0x27]=17;Array.Copy(initialDescriptor,0,d,0x28,0x3c);
            Array.Copy(script.event_recording.records,0,d,0x68,8*0x58);
            Put(d,0x328,script.event_recording.index,2);
            for(var i=0;i<8;i++)Put(d,0x32e+i*2,parameters[i],2);
            for(var i=0;i<9;i++)Put(d,0x340+i*4,script.feeling_cache[i],4);
            Put(d,0x3c8,unchecked((uint)session.Evaluation.Points),4);
            Put(d,0x3dc,unchecked((uint)session.Evaluation.PossiblePoints),4);
            for(var i=0;i<16;i++)Put(d,0x3fe+i*2,script.choice_replay.choices[i],2);
            Array.Copy(script.flags,24,d,0x437,16);
            Put(d,0x454,initialWeather,4);Put(d,0x45c,session.State.NativeWeather.date.selected,4);
            for(var i=0;i<4;i++)
            {Put(d,0x46c+i*2,unchecked((ushort)selectedGrades[i]),2);Put(d,0x47c+i*2,unchecked((ushort)biorhythm[i]),2);}
            Put(d,0x484,script.carried_present_484.Value,2);Array.Copy(script.random_cache,0,d,0x4e2,10);
            d[0x4ec]=script.byte_4ec;d[0x4f8]=appearance.Event;Put(d,0x4fc,appearance.Type,4);
            Array.Copy(qualifications,0,d,0x500,10);
            Put(c,0x3c,(uint)session.Entry.DateType,4);Put(c,0x40,unchecked((ushort)session.Entry.MainMap),2);
            c[0x42]=(byte)session.Entry.ScheduledAt.Hour;c[0x43]=(byte)session.Entry.ScheduledAt.Minute;
            var clock=session.Entry.ExecutedAt;Put(c,0x44,(uint)clock.Year,4);
            c[0x48]=(byte)clock.Month;c[0x49]=(byte)clock.Day;c[0x4a]=(byte)clock.DayOfWeek;c[0x4b]=(byte)clock.Hour;
            c[0x4c]=(byte)clock.Minute;c[0x4d]=(byte)clock.Second;Put(c,0x4e,(ushort)clock.Millisecond,2);
            c[0x6c]=clockMode;c[0x6d]=script.context_umbrella.Value;
            return new Source{Date=d,Context=c};
        }
        private static uint Argument(NativeCommandContext context,int fromTop)=>context.Arguments.Count>fromTop
            ? context.RequireArgument(context.Arguments.Count-1-fromTop) : 0;
        private static void Put(byte[] bytes,int offset,uint value,int count)
        {for(var i=0;i<count;i++)bytes[offset+i]=(byte)(value>>(i*8));}
    }

    public sealed partial class LovePlusLoverDateScriptState
    {
        //1027/1028 expose the second16 flags, not837/838's first24 flags.
        public void SetArchiveFlag(uint index,bool value){if(index<16)state.flags[24+index]=(byte)(value?1:0);}
        public int GetArchiveFlag(uint index)=>index<16 ? unchecked((sbyte)state.flags[24+index]) : 0;
    }
}
