using System;
using System.Collections.Generic;
using System.Linq;

namespace LovePlus.Scenario
{
    /// <summary>TownMapSpot's manual map task. A task belongs to one VM,
    /// while confirmed selections belong to the shared ScriptProcess.</summary>
    public sealed class LovePlusLoverDateRainyMapSelection : IDisposable
    {
        public sealed class Choice
        {
            public int Area { get; }
            public int Spot { get; }
            internal Choice(int area, int spot) { Area = area; Spot = spot; }
        }

        //Original mode5 kind1 rows, including4d66ac's fixed4884a4
        //restaurant substitutions. No downloaded map-arrangement owner.
        private static readonly Choice[] mealLocations =
        {
            new Choice(0, 12), new Choice(0, 13), new Choice(0, 11),
            new Choice(1, 109), new Choice(2, 207), new Choice(2, 206),
            new Choice(3, 307), new Choice(3, 308), new Choice(4, 407),
            new Choice(6, 606), new Choice(6, 607), new Choice(6, 601)
        };
        [Serializable]
        public sealed class Snapshot
        {
            public short selected_map = -1;
            public bool pending;
            public bool awaiting_publication;
            public short uncommitted_map = -1;
            public LovePlusLoverDateStageRules.Clock clock;
            public uint weather;
            public int[] candidates = Array.Empty<int>();
            public uint mode = 6;
            public int area = -1;
        }

        private readonly ScenarioGameState game;
        private readonly LovePlusLoverDateStageRules.Clock processClock;
        private readonly Func<uint?> processWeather;
        private readonly LovePlusLoverCalendar calendar;
        private readonly Action<LovePlusLoverDateRainyMapSelection> show;
        private readonly Func<int[]> visitedMaps;
        private readonly bool questMap;
        private short selectedMap = -1;
        private short pendingMap = -1;
        private bool disposed, hasChoice;
        private ScenarioRuntime processRuntime;
        private LovePlusLoverScriptProcessState boundProcess;
        private LovePlusLoverDateStageContext boundStage;

        public short SelectedMap => boundProcess?.SelectedScriptMap ?? processRuntime?.SelectedScriptMap ?? selectedMap;
        public uint NativeSelectedMap => unchecked((uint)SelectedMap);
        public bool IsQuestMap => questMap;
        public ScenarioAsyncTicket Ticket { get; private set; }
        public ScenarioAsyncTicket PendingTicket => Ticket;
        public bool IsPending => Ticket != null;
        public bool IsDisposed => disposed;
        public LovePlusLoverDateStageRules.Clock MenuClock { get; private set; }
        public uint MenuWeather { get; private set; }
        public uint Mode { get; private set; } = 6;
        public int Area { get; private set; } = -1;
        public IReadOnlyList<Choice> Candidates { get; private set; } = Array.AsReadOnly(Array.Empty<Choice>());

        public LovePlusLoverDateRainyMapSelection(ScenarioGameState game,
            LovePlusLoverDateStageRules.Clock processClock, Func<uint?> processWeather,
            LovePlusLoverCalendar calendar, Action<LovePlusLoverDateRainyMapSelection> show,
            Func<int[]> visitedMaps = null, bool questMap = false)
        {
            this.game = game ?? throw new ArgumentNullException(nameof(game));
            this.processClock = processClock;
            this.processWeather = processWeather ?? throw new ArgumentNullException(nameof(processWeather));
            this.calendar = calendar;
            this.show = show ?? throw new ArgumentNullException(nameof(show));
            this.visitedMaps = visitedMaps;
            this.questMap = questMap;
        }

        public void BindRegisteredProcess(ScenarioRuntime runtime)
        {
            if (disposed) throw new ObjectDisposedException(nameof(LovePlusLoverDateRainyMapSelection));
            if (runtime == null || !ReferenceEquals(runtime.GameState, game) ||
                (questMap ? runtime.LoverDateStageContext != null :
                    !ReferenceEquals(runtime.LoverDateStageContext?.RainyMap, this)))
                throw new InvalidOperationException("The map requires its actual script Process.");
            if (ReferenceEquals(processRuntime, runtime)) return;
            if (processRuntime != null) throw new InvalidOperationException("Cannot transfer a map between Processes.");
            var process = LovePlusScriptProcessCommands.GetProcess(runtime);
            if (process == null)
                throw new InvalidOperationException("The map requires an observed original Process.");
            processRuntime = runtime;
            boundStage = runtime.LoverDateStageContext;
            boundProcess = process;
            runtime.ExecutionCompleted += (_, steps) => Dispose();
            runtime.ExecutionFaulted += error => Dispose();
        }

        public bool OwnsProcess(ScenarioRuntime runtime) => !disposed && runtime != null &&
            ReferenceEquals(processRuntime, runtime) && ReferenceEquals(runtime.LoverDateStageContext, boundStage) &&
            boundProcess?.Kvs.IsDisposed == false &&
            (questMap || boundStage?.IsDisposed == false && ReferenceEquals(boundStage.RainyMap, this)) &&
            ReferenceEquals(LovePlusScriptProcessCommands.GetProcess(runtime), boundProcess) &&
            runtime.Status is not (ScenarioRuntimeStatus.Completed or ScenarioRuntimeStatus.Faulted);

        internal static ScenarioCommandResult ReadProcessResult(NativeCommandContext command)
        {
            if (command.Runtime.LoverDateStageContext?.IsDisposed == true)
                throw new InvalidOperationException("The map result's stage has retired.");
            var process = LovePlusScriptProcessCommands.GetProcess(command.Runtime);
            return ScenarioCommandResult.Completed(unchecked((uint)(process?.SelectedScriptMap ?? -1)));
        }

        public bool PollCompletion(ScenarioRuntime runtime)
        {
            if (disposed || (processRuntime != null && !OwnsProcess(runtime))) return false;
            if (hasChoice)
            {
                //3ec80c publishes and retires the map, but this poll is
                //still busy. A later poll reaches the absent-child branch.
                PublishChoice();
                return false;
            }
            return !IsPending;
        }

        public static IReadOnlyList<LovePlusLoverAppointmentCatalog.Entry> BuildCandidates(
            ScenarioGameState game, LovePlusLoverDateStageRules.Clock clock, uint weather,
            LovePlusLoverCalendar calendar, int excludedFirst = -1, int excludedSecond = -1)
        {
            if (game == null) throw new ArgumentNullException(nameof(game));
            Func<bool> summer = null;
            if (calendar != null) summer = () =>
            {
                var day = new DateTime(checked((int)clock.year), clock.month, clock.day);
                if (!calendar.TryIsDay(day, 129, out var active))
                    throw new InvalidOperationException("Original map menu calendar129 is unavailable.");
                return active;
            };
            // Entries is the ordered kind2 catalogue with signed MapParam+7>0.
            // No current-region, current-map, visit counter, ability or opening
            // gate belongs to mode6. Cinema and gallery remain ordinary rows.
            return Array.AsReadOnly(LovePlusLoverAppointmentCatalog.Entries.Where(row =>
                row.Spot != excludedFirst && row.Spot != excludedSecond &&
                LovePlusFriendSpotHistory.ReadLevel(game, row.Spot) > 0 &&
                !LovePlusLoverDateDestinationRules.NeedsChangeWithoutMapOverrides(weather, row.Spot,
                    unchecked((sbyte)clock.month), unchecked((sbyte)clock.hour), summer)).ToArray());
        }

        public static IReadOnlyList<Choice> BuildMealCandidates(ScenarioGameState game, int area) =>
            Array.AsReadOnly(mealLocations.Where(row => row.Area == area &&
                LovePlusFriendSpotHistory.ReadLevel(game, row.Spot) > 0).ToArray());

        public static IReadOnlyList<Choice> BuildExtraCandidates(ScenarioGameState game,
            LovePlusLoverDateStageRules.Clock clock, uint weather, LovePlusLoverCalendar calendar,
            int firstVisited, int secondVisited)
        {
            var candidates = BuildCandidates(game, clock, weather, calendar,
                LovePlusLoverDateLocationVisits.RootMap(firstVisited),
                LovePlusLoverDateLocationVisits.RootMap(secondVisited));
            return Array.AsReadOnly(candidates.Where(row => IsOpenForExtra(row.Spot, clock, calendar))
                .Select(row => new Choice(row.Area, row.Spot)).ToArray());
        }

        private static bool IsOpenForExtra(int spot, LovePlusLoverDateStageRules.Clock clock,
            LovePlusLoverCalendar calendar)
        {
            //54b9d0's band3 begins at18:00.4d5df0 applies this gate in
            //mode4, in addition to the shared weather suitability predicate.
            if (clock.hour < 18) return true;
            switch (spot)
            {
                case 2: case 7: case 8: case 204: case 208: case 209:
                case 210: case 213: case 403: case 404: case 405: case 416:
                    return false;
                case 201:
                    if (calendar == null) return false;
                    var date = new DateTime((int)clock.year, clock.month, clock.day);
                    foreach (var query in new[] { 115, 117, 121 })
                    {
                        if (!calendar.TryIsDay(date, query, out var special))
                            throw new InvalidOperationException("Extra destination closing calendar is unavailable.");
                        if (special) return true;
                    }
                    return false;
                default: return true;
            }
        }

        public ScenarioAsyncTicket Begin(uint mode = 6, int sourceBackground = -1, ushort timeMask = 0)
        {
            if (disposed) throw new ObjectDisposedException(nameof(LovePlusLoverDateRainyMapSelection));
            if (processRuntime != null && !OwnsProcess(processRuntime))
                throw new InvalidOperationException("The map belongs to a retired Process.");
            if (!SupportsMode(mode)) throw new NotSupportedException("Unsupported map mode: " + mode);
            var weather = processWeather();
            if (!weather.HasValue) throw new InvalidOperationException("Map selection requires this ScriptProcess's weather snapshot.");
            //3e9fe8 ->6022d0 copies year/month/day/hour, not minutes/seconds.
            var clock = LovePlusLoverDateStageRules.Clock.FromDateTime(new DateTime(
                checked((int)processClock.year), processClock.month, processClock.day, processClock.hour, 0, 0));
            clock = new LovePlusMapSelectionInput(mode, unchecked((short)sourceBackground), timeMask).CaptureClock(clock);
            var visited = mode == 4 ? visitedMaps?.Invoke() : null;
            if (mode == 4 && (visited == null || visited.Length < 2))
                throw new InvalidOperationException("Additional destination requires the actual Date visit slots.");
            var area = mode == 5 ? LovePlusSpotAreaRules.Area(unchecked((uint)sourceBackground)) : -1;
            if (mode == 5 && (area < 0 || area > 6 || area == 5)) area = 0;
            var candidates = questMap ? Array.AsReadOnly(LovePlusLoverTownMap.QuestDestinations(game, mode)
                    .Select(row => new Choice(row.Area, row.Spot)).ToArray()) :
                mode == 4 ? BuildExtraCandidates(game, clock, weather.Value, calendar, visited[0], visited[1]) :
                mode == 5 ? BuildMealCandidates(game, area) :
                Array.AsReadOnly(BuildCandidates(game, clock, weather.Value, calendar)
                    .Select(row => new Choice(row.Area, row.Spot)).ToArray());
            Mode = mode;
            Area = area;
            MenuClock = clock;
            MenuWeather = weather.Value;
            Candidates = candidates;
            SetSelection(-1);
            //3e9fe8 reconfigures an existing child without replacing its task
            //or ready/selection bytes. A ready child still publishes its choice
            //at the retained completion poll; an open child keeps its ticket.
            if (hasChoice) return Ticket;
            pendingMap = -1;
            Ticket ??= CreateTicket();
            var ticket = Ticket;
            //An empty list remains pending. No native fallback or automatic
            //first choice has been observed for this manual menu.
            show(this);
            return ticket;
        }

        public bool TryComplete(ScenarioAsyncTicket ticket, int map)
        {
            if (disposed || (processRuntime != null && !OwnsProcess(processRuntime)) ||
                Ticket == null || ticket == null || ticket.Id != Ticket.Id ||
                map != -1 && !Candidates.Any(row => row.Spot == map)) return false;
            //-1 means the UI completed without a selection. This does not
            //assert that a Cancel button is visible in the original frontend.
            pendingMap = checked((short)map);
            hasChoice = true;
            Ticket = null;
            //Standalone callers without a Process poll keep their direct
            //completion contract. The formal host binds before showing input.
            if (processRuntime == null) PublishChoice();
            return true;
        }

        private void PublishChoice()
        {
            SetSelection(pendingMap);
            //3ecf74..3ecf90 ->6efa5c writes common global1. This is separate
            //from the VM branch condition and native1's resume return value.
            game.WriteGlobal(1, pendingMap == -1 ? 1u : 0u);
            hasChoice = false;
            pendingMap = -1;
        }

        public Snapshot CaptureSnapshot() => new Snapshot
        {
            selected_map = SelectedMap, pending = IsPending, awaiting_publication = hasChoice,
            uncommitted_map = pendingMap, clock = MenuClock,
            weather = MenuWeather, candidates = Candidates.Select(row => row.Spot).ToArray(), mode = Mode, area = Area
        };

        public void RestoreSnapshot(Snapshot snapshot)
        {
            if (disposed) throw new ObjectDisposedException(nameof(LovePlusLoverDateRainyMapSelection));
            if (snapshot == null) throw new ArgumentNullException(nameof(snapshot));
            if (IsPending || hasChoice) throw new InvalidOperationException("Cannot replace an active map menu.");
            if (snapshot.candidates == null || snapshot.candidates.Distinct().Count() != snapshot.candidates.Length ||
                snapshot.pending && snapshot.awaiting_publication ||
                (snapshot.pending || snapshot.awaiting_publication) && snapshot.selected_map != -1 ||
                snapshot.uncommitted_map != -1 && !snapshot.awaiting_publication)
                throw new ArgumentException("Invalid map menu snapshot.", nameof(snapshot));
            //An already-ready original child keeps its chosen+6c when124
            //reconfigures mode/area. The saved choice may therefore belong to
            //the previous candidates, until the retained poll publishes it.
            if (!SupportsMode(snapshot.mode)) throw new ArgumentException("Invalid saved map mode.");
            var candidates = snapshot.candidates.Select(spot => snapshot.mode == 5 ?
                mealLocations.Single(row => row.Spot == spot && row.Area == snapshot.area) :
                new Choice(questMap ? spot / 100 : LovePlusLoverAppointmentCatalog.Find(spot).Area, spot)).ToArray();
            //The list was captured when the menu opened. Do not recalculate it
            //from a weather/history owner that may have changed since then.
            Candidates = Array.AsReadOnly(candidates);
            MenuClock = snapshot.clock;
            MenuWeather = snapshot.weather;
            Mode = snapshot.mode;
            Area = snapshot.area;
            SetSelection(snapshot.selected_map);
            hasChoice = snapshot.awaiting_publication;
            pendingMap = snapshot.uncommitted_map;
            Ticket = snapshot.pending ? CreateTicket() : null;
        }

        public void ShowPending()
        {
            if (IsPending) show(this);
        }

        public void Dispose()
        {
            disposed = true;
            //Stage exit abandons the task. It is not a UI completion, does not
            //publish a selection, and makes every old ticket invalid.
            Ticket = null;
            hasChoice = false;
            pendingMap = -1;
        }

        public void Configure(NativeCommandRegistry commands, byte scriptReplay = 0)
        {
            if (commands == null) throw new ArgumentNullException(nameof(commands));
            commands.Register(124, c => OpenFromScript(c, scriptReplay), replace: true);
            if (processRuntime == null)
                commands.Register(818, _ => ScenarioCommandResult.Completed(NativeSelectedMap), replace: true);
        }

        public static void ConfigureQuest(NativeCommandRegistry commands, ScenarioRuntime runtime,
            byte replay, Action<LovePlusLoverDateRainyMapSelection> show, Action validate)
        {
            if (!commands.TryGetHandler(124, out var previous))
                throw new InvalidOperationException("A quest map requires the existing script map command.");
            LovePlusLoverDateRainyMapSelection task = null;
            commands.Register(124, c =>
            {
                if (c.Arguments.Count == 0 || c.RequireLastArgument() is not (8 or 9)) return previous(c);
                if (!ReferenceEquals(c.Runtime, runtime))
                    throw new InvalidOperationException("The quest map belongs to another VM.");
                validate?.Invoke();
                var process = LovePlusScriptProcessCommands.GetProcess(runtime);
                if (process == null || process.Replay != 0)
                    return ScenarioCommandResult.Completed((uint)c.Arguments.Count);
                if (task == null)
                {
                    var clock = runtime.ScriptInputClock ??
                        throw new InvalidOperationException("The quest map's Process clock was not captured.");
                    task = new LovePlusLoverDateRainyMapSelection(runtime.GameState,
                        LovePlusLoverDateStageRules.Clock.FromDateTime(clock), () => runtime.ScriptWeather,
                        null, show, questMap: true);
                    task.BindRegisteredProcess(runtime);
                }
                return task.OpenFromScript(c, process.Replay);
            }, commands.GetImplementationStatus(124), replace: true);
        }

        private ScenarioCommandResult OpenFromScript(NativeCommandContext command, byte replay)
        {
            var count = command.Arguments.Count;
            if (processRuntime != null && !OwnsProcess(command.Runtime))
                throw new InvalidOperationException("The map belongs to a retired Process.");
            //The bound actual Process is authoritative. The explicit replay
            //input is retained only for independent component adapters.
            if ((boundProcess?.Replay ?? replay) != 0)
                return ScenarioCommandResult.Completed((uint)count);
            var input = LovePlusMapSelectionInput.Parse(command.Arguments);
            // Only the retained 124 poll in native1 may publish a choice.
            Begin(input.Mode, input.SourceBackground, input.TimeMask);
            return ScenarioCommandResult.Completed((uint)count);
        }

        private bool SupportsMode(uint mode) => questMap ? mode is 8 or 9 : mode is 4 or 5 or 6;

        private void SetSelection(short result)
        {
            if (processRuntime == null) selectedMap = result;
            else boundProcess.SelectedScriptMap = result;
        }

        private static ScenarioAsyncTicket CreateTicket() =>
            new ScenarioAsyncTicket(ScenarioTicketKind.Platform, label: "lover-date-rainy-map");
    }
}
