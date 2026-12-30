using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using LovePlus.Scenario;

namespace LovePlus.Demo.Bee
{
    /// <summary>
    /// Formal {t,k,a}134 ScenarioRuntime + LovePlusMiniGameScriptProcess VM driver.
    /// Executes L_0410 setup, polls opcode 87 / native 558 (mgScriptCall), presents
    /// dialogues, motions, faces, 3-choice Q&A (21..30) and 2-choice TwinBee loan prompts (221..223),
    /// and formally retires via exit selector 1000.
    /// </summary>
    internal sealed class CompanionScriptVm : IScenarioPresentationSink, IDisposable
    {
        readonly ScenarioRuntime vm;
        readonly LovePlusMiniGameScriptProcess process;
        readonly ulong routeKey;
        readonly TwinTalk.Line active = new TwinTalk.Line();
        bool capturing;
        bool disposed;

        internal Action<uint, bool> MotionPlayed;
        internal Action<uint, bool> FaceChanged;
        internal bool IsCompleted => vm.Status == ScenarioRuntimeStatus.Completed;
        internal bool WaitingForScriptCall =>
            vm.Status == ScenarioRuntimeStatus.Suspended &&
            vm.PendingTicket?.Kind == ScenarioTicketKind.MiniGameScriptCall;
        internal bool WaitingForChoice =>
            vm.Status == ScenarioRuntimeStatus.Suspended &&
            vm.PendingTicket?.Kind == ScenarioTicketKind.Choice;

        internal CompanionScriptVm(string romRoot, int girl)
            : this(LoadScenarioDocument(romRoot, girl, out var sceneDoc), sceneDoc)
        {
        }

        internal CompanionScriptVm(ScenarioIrDocument scenarioDoc, SceneDataDocument sceneDoc)
        {
            if (scenarioDoc == null) throw new ArgumentNullException(nameof(scenarioDoc));
            if (sceneDoc == null) throw new ArgumentNullException(nameof(sceneDoc));
            var scenarioObject = scenarioDoc.RequireObject(0);
            if (scenarioObject.route == null)
                throw new InvalidOperationException("Companion 134 object has no SBN2 route.");
            routeKey = scenarioObject.route.Key;

            var scripts = new ScenarioScriptCatalog().Add(scenarioDoc);
            var presentations = new SceneDataPresentationCatalog().Add(scenarioDoc, sceneDoc);
            var commands = LovePlusNativeCommands.CreateDefault(this);
            vm = new ScenarioRuntime(new ScenarioGameState(), commands,
                new SceneDataPresentationDispatchHandler(presentations, this), scripts)
            {
                LoverScriptProcess = new LovePlusLoverScriptProcessState()
            };
            process = new LovePlusMiniGameScriptProcess(vm);
            vm.Start(scenarioObject);
            DrainToInteractiveOrLoop();
        }

        static ScenarioIrDocument LoadScenarioDocument(string root, int girl, out SceneDataDocument sceneDoc)
        {
            string name = new[] { "t134", "k134", "a134" }[Math.Max(0, Math.Min(2, girl))];
            ScenarioIrDocument ir;
            using (var file = File.OpenRead(Path.Combine(root, "scenarios", "script", name + ".scenario.json.gz")))
            using (var stream = new GZipStream(file, CompressionMode.Decompress))
            using (var reader = new StreamReader(stream))
                ir = ScenarioIrDocument.FromJson(reader.ReadToEnd());

            var dir = Path.Combine(root, "scene-data");
            using (var pack = new SceneDataPackReader(
                File.ReadAllText(Path.Combine(dir, "scene_data_index_v1.json")),
                Path.Combine(dir, "loveplus_scene_data_v1.pack")))
                sceneDoc = pack.ReadScene("lp2:script:" + name);
            return ir;
        }

        void DrainToInteractiveOrLoop()
        {
            for (int guard = 0; guard < 48 && vm.Status == ScenarioRuntimeStatus.Suspended; guard++)
            {
                var t = vm.PendingTicket;
                if (t == null ||
                    t.Kind == ScenarioTicketKind.MiniGameScriptCall ||
                    t.Kind == ScenarioTicketKind.Dialogue ||
                    t.Kind == ScenarioTicketKind.Choice)
                    return;
                vm.Resume(t);
            }
        }

        bool EnsureAtScriptCallLoop(bool force)
        {
            if (disposed || vm.Status != ScenarioRuntimeStatus.Suspended) return false;
            DrainToInteractiveOrLoop();
            var ticket = vm.PendingTicket;
            if (ticket == null) return false;
            if (ticket.Kind == ScenarioTicketKind.MiniGameScriptCall) return true;
            if (!force) return false;
            if (ticket.Kind == ScenarioTicketKind.Choice)
            {
                uint dismiss = ticket.ChoiceResultEncoding == ScenarioChoiceResultEncoding.ZeroBased ? 0u : Math.Max(1u, ticket.Payload);
                vm.Resume(ticket, dismiss);
            }
            else if (ticket.Kind == ScenarioTicketKind.Dialogue)
            {
                vm.Resume(ticket);
            }
            DrainToInteractiveOrLoop();
            // A dialogue followed immediately by a choice group may now sit on Choice; dismiss it if forcing.
            if (vm.Status == ScenarioRuntimeStatus.Suspended && vm.PendingTicket?.Kind == ScenarioTicketKind.Choice)
            {
                var ct = vm.PendingTicket;
                uint dismiss = ct.ChoiceResultEncoding == ScenarioChoiceResultEncoding.ZeroBased ? 0u : Math.Max(1u, ct.Payload);
                vm.Resume(ct, dismiss);
                DrainToInteractiveOrLoop();
            }
            return vm.Status == ScenarioRuntimeStatus.Suspended &&
                   vm.PendingTicket?.Kind == ScenarioTicketKind.MiniGameScriptCall;
        }

        internal bool TryInvokeSelector(int selector, bool force, out TwinTalk.Line line)
        {
            line = null;
            if (selector <= 0 || selector >= ushort.MaxValue) return false;
            if (!EnsureAtScriptCallLoop(force)) return false;

            active.Voice = 0;
            active.Motion = 0;
            active.Face = 0;
            active.ReturnMotion = 1303;
            active.ReturnFace = 0;
            active.Text = null;
            active.Options = Array.Empty<string>();

            capturing = true;
            try
            {
                if (!process.TryQueueResponse(routeKey | (uint)selector) || !process.TryAdvance())
                    return false;
                DrainToInteractiveOrLoop();
                // Choice selectors (21..30 Q&A and 221..223 Loan) dispatch dialogue first and
                // immediately follow with dispatch_id_group; step past Dialogue to expose Options simultaneously.
                if (vm.Status == ScenarioRuntimeStatus.Suspended &&
                    vm.PendingTicket?.Kind == ScenarioTicketKind.Dialogue &&
                    ((selector >= 21 && selector <= 30) || (selector >= 221 && selector <= 223)))
                {
                    vm.Resume(vm.PendingTicket);
                    DrainToInteractiveOrLoop();
                }
            }
            finally
            {
                capturing = false;
            }

            line = new TwinTalk.Line
            {
                Voice = active.Voice,
                Motion = active.Motion,
                Face = active.Face,
                ReturnMotion = active.ReturnMotion,
                ReturnFace = active.ReturnFace,
                Text = active.Text,
                Options = active.Options
            };
            return true;
        }

        internal void CompleteDialogue()
        {
            if (disposed || vm.Status != ScenarioRuntimeStatus.Suspended) return;
            if (vm.PendingTicket?.Kind == ScenarioTicketKind.Dialogue)
            {
                vm.Resume(vm.PendingTicket);
                DrainToInteractiveOrLoop();
            }
        }

        internal void ReplyChoice(int zeroBasedOption)
        {
            if (disposed || vm.Status != ScenarioRuntimeStatus.Suspended) return;
            if (vm.PendingTicket?.Kind != ScenarioTicketKind.Choice) return;
            var t = vm.PendingTicket;
            uint maxChoice = Math.Max(1u, t.Payload);
            uint encoded;
            if (t.ChoiceResultEncoding == ScenarioChoiceResultEncoding.ZeroBased)
                encoded = zeroBasedOption >= 0 ? Math.Min((uint)zeroBasedOption, maxChoice - 1u) : maxChoice - 1u;
            else
                encoded = zeroBasedOption >= 0 ? Math.Min((uint)(zeroBasedOption + 1), maxChoice) : maxChoice;
            vm.Resume(t, encoded);
            DrainToInteractiveOrLoop();
        }

        internal bool Retire()
        {
            if (disposed) return false;
            if (vm.Status == ScenarioRuntimeStatus.Completed) return true;
            if (!EnsureAtScriptCallLoop(force: true)) return false;
            if (!process.TryQueueResponse(routeKey | 1000ul) || !process.TryAdvance())
                return false;
            DrainToInteractiveOrLoop();
            return vm.Status == ScenarioRuntimeStatus.Completed;
        }

        public void ShowDialogue(SceneDialogueLine line)
        {
            if (!capturing || line == null) return;
            active.Text = line.Text;
            if (line.VoiceId != 0) active.Voice = line.VoiceId;
        }

        public void PlayVoice(uint voiceId)
        {
            if (capturing && voiceId != 0) active.Voice = voiceId;
        }

        public void PlayMotion(uint motionSelector, bool queued)
        {
            if (capturing)
            {
                if (queued) active.ReturnMotion = motionSelector;
                else active.Motion = motionSelector;
            }
            MotionPlayed?.Invoke(motionSelector, queued);
        }

        public void SetFace(uint faceSelector, bool queued)
        {
            if (capturing)
            {
                if (queued) active.ReturnFace = faceSelector;
                else active.Face = faceSelector;
            }
            FaceChanged?.Invoke(faceSelector, queued);
        }

        public void SetBackground(uint backgroundSelector) { }

        public void ShowChoiceCandidates(IReadOnlyList<SceneChoiceCandidate> choices)
        {
            if (!capturing || choices == null) return;
            active.Options = choices.Select(c => c?.Text ?? string.Empty).ToArray();
        }

        public void Dispose()
        {
            if (disposed) return;
            try { Retire(); }
            catch { /* best-effort formal VM exit */ }
            disposed = true;
            process?.Dispose();
        }
    }

    // Fallback static {t,k,a}134 reader when formal VM commands are not mounted.
    internal sealed class TwinTalk
    {
        internal sealed class Line
        {
            internal uint Voice, Motion, Face, ReturnMotion=1303, ReturnFace;
            internal string Text;
            internal string[] Options=Array.Empty<string>();
        }
        readonly Dictionary<int,Line> lines=new Dictionary<int,Line>();
        internal Line Get(int selector)=>lines.TryGetValue(selector,out var line)?line:null;

        internal TwinTalk(string root,int girl)
        {
            string name=new[]{"t134","k134","a134"}[girl];
            ScenarioObjectIr script;
            using(var file=File.OpenRead(Path.Combine(root,"scenarios","script",name+".scenario.json.gz")))
            using(var stream=new GZipStream(file,CompressionMode.Decompress))
            using(var reader=new StreamReader(stream))
                script=ScenarioIrDocument.FromJson(reader.ReadToEnd()).RequireObject(0);
            var dir=Path.Combine(root,"scene-data");
            SceneDataObject data;
            using(var pack=new SceneDataPackReader(File.ReadAllText(Path.Combine(dir,"scene_data_index_v1.json")),
                Path.Combine(dir,"loveplus_scene_data_v1.pack")))
                data=pack.ReadScene("lp2:script:"+name).RequireObject(0);

            var byLabel=new Dictionary<string,ScenarioBasicBlock>(StringComparer.Ordinal);
            foreach(var b in script.blocks)
                if(!string.IsNullOrEmpty(b.label) && !byLabel.ContainsKey(b.label))
                    byLabel.Add(b.label,b);

            foreach(var entry in script.entry_points)
            {
                if(!byLabel.TryGetValue(entry.target,out var current)) continue;
                var line=new Line();
                var visited=new HashSet<string>(StringComparer.Ordinal);
                while(current!=null && visited.Add(current.label))
                {
                    string nextLabel=null;
                    bool stopAtSuspend=false;
                    foreach(var op in current.operations)
                    {
                        if(op.op=="call_native")
                        {
                            if(op.function_id==558 && (!string.IsNullOrWhiteSpace(line.Text) || line.Motion!=0))
                            {
                                stopAtSuspend=true;
                                break;
                            }
                            if(op.arguments?.Length>0)
                            {
                                var arg=op.arguments[op.arguments.Length-1].value;
                                if(arg?.kind=="constant" && arg.value!=null)
                                {
                                    uint id=unchecked((uint)(long)arg.value);
                                    switch(op.function_id)
                                    {
                                        case 50: if(line.Motion==0 || string.IsNullOrEmpty(line.Text)) line.Motion=id; break;
                                        case 53: if(line.Face==0 || string.IsNullOrEmpty(line.Text)) line.Face=id; break;
                                        case 52: line.ReturnMotion=id; break;
                                        case 54: line.ReturnFace=id; break;
                                    }
                                }
                            }
                        }
                        else if(op.op=="dispatch_id")
                        {
                            var r=Array.Find(data.records,x=>x.index==op.dispatch_id);
                            if(r!=null && r.kind=="dialogue" && string.IsNullOrWhiteSpace(line.Text))
                            {
                                line.Text=data.TextAt(r.dialogue_text_index);
                                if(r.values?.Length>0) line.Voice=(uint)(r.values[0].voice?.voice_id??0);
                            }
                        }
                        else if(op.op=="dispatch_id_group" && op.dispatch_ids?.Length>0 && line.Options.Length==0)
                        {
                            line.Options=Array.ConvertAll(op.dispatch_ids,i=>
                            {
                                var rec=Array.Find(data.records,r=>r.index==i);
                                return rec!=null ? data.TextAt(rec.option_text_index) : string.Empty;
                            });
                        }
                    }
                    if(!stopAtSuspend && current.terminator!=null)
                    {
                        if(current.terminator.op=="jump" && !string.IsNullOrEmpty(current.terminator.target))
                            nextLabel=current.terminator.target;
                        else if(current.terminator.op=="fallthrough" && !string.IsNullOrEmpty(current.terminator.fallthrough))
                            nextLabel=current.terminator.fallthrough;
                    }
                    if(stopAtSuspend || nextLabel==null || !byLabel.TryGetValue(nextLabel,out current))
                        break;
                }
                if(!string.IsNullOrWhiteSpace(line.Text) || line.Motion!=0 || line.Face!=0)
                    lines[entry.selector]=line;
            }
        }
    }

    // Idle question checks follow the original 1800/300 update counters (or 80/100 in Kung-Fu
    // after first handoff) and the 20 + 3 per failed check probability (FUN_004e9fdc..004ea83c).
    internal sealed class TwinConversation
    {
        readonly Random random;
        readonly int[] questions={21,22,23,24,25,26,27,28,29,30};
        int cursor, next=1800, chance=20, askedCount;
        internal int RepeatInterval { get; set; } = 300;
        internal int AnswerTicks {get;private set;}
        internal bool Asking=>AnswerTicks>0;
        internal TwinConversation(int seed)
        {
            random=new Random(seed);
            Shuffle();
        }
        void Shuffle()
        {
            for(int i=9;i>0;i--)
            {
                int j=random.Next(i+1);
                int tmp=questions[i];questions[i]=questions[j];questions[j]=tmp;
            }
        }
        internal int Check(bool force)
        {
            if(Asking || (!force && askedCount>=10) || (!force && --next>0)) return 0;
            next=RepeatInterval;
            if(!force && random.Next(100)>=chance){chance+=3;return 0;}
            chance=20;
            if(cursor==10){Shuffle();cursor=0;}
            if(!force) askedCount++;
            AnswerTicks=135;
            return questions[cursor++];
        }
        internal int Answer(int option)
        {
            if(!Asking) return 0;
            AnswerTicks=0;
            // Event 14 for response 1, 15 for responses 2/3, 16 on timeout.
            return (option<0?161:option==0?141:151)+random.Next(3);
        }
        internal int TickAnswer()=>AnswerTicks==1?Answer(-1):CountDown();
        int CountDown(){if(Asking) AnswerTicks--;return 0;}
    }

    /// <summary>
    /// Exact mgSteadyGirl (0x4e9724..0x4eb360) stress gauge, personality-indexed speech
    /// selector mapping (DAT_007edf34), touch reaction, and Miracle chant/prank state machine.
    /// </summary>
    internal sealed class MgCompanionState
    {
        static readonly int[] Off5 = { 4, 3, 0, 1, 2 };
        static readonly int[] Off3 = { 2, 2, 0, 1, 1 };

        readonly Random rng;
        readonly bool[] miracleSlots = new bool[8];

        internal int HeroineId { get; }
        internal int Personality { get; }
        internal int Stress { get; private set; }
        internal bool RefusedLoan { get; private set; }

        // Miracle chant & shared cabinet prank states (60 Hz ticks)
        internal int ChantTicks { get; private set; }
        internal bool Chanting => ChantTicks > 0;
        internal int PendingSlot { get; private set; } = -1;
        internal bool PendingForcePrank { get; private set; }
        internal int BannerTicks { get; private set; }
        internal bool LastMiracleWasPrank { get; private set; }
        internal string LastMiracleTitle { get; private set; }

        internal int BlackoutTicks { get; private set; }
        internal int EnrageTicks { get; private set; }
        internal bool Unplugged { get; private set; }
        internal int UnpluggedExitTicks60 { get; private set; }

        // FUN_00504a68: flickers open briefly at 18..21 and 2..5 ticks left
        internal bool IsBlackoutCovered =>
            BlackoutTicks > 0 && !(BlackoutTicks >= 18 && BlackoutTicks <= 21) && !(BlackoutTicks >= 2 && BlackoutTicks <= 5);

        internal MgCompanionState(int heroineId, int personality, int seed)
        {
            HeroineId = Math.Max(0, Math.Min(2, heroineId));
            Personality = Math.Max(0, Math.Min(4, personality));
            rng = new Random(seed);
            ResetSession();
        }

        internal void ResetSession()
        {
            Stress = 0;
            RefusedLoan = false;
            ChantTicks = 0;
            PendingSlot = -1;
            PendingForcePrank = false;
            BannerTicks = 0;
            LastMiracleWasPrank = false;
            LastMiracleTitle = null;
            BlackoutTicks = 0;
            EnrageTicks = 0;
            Unplugged = false;
            UnpluggedExitTicks60 = 0;
            for (int i = 0; i < miracleSlots.Length; i++) miracleSlots[i] = true;
        }

        void AddStress(int delta) => Stress = Math.Max(0, Stress + delta);

        internal int StartGreeting() => 1 + Off3[Personality];
        internal int PreStartGreeting() => 71 + rng.Next(3);
        internal int IdleChatter() => 11 + rng.Next(5);
        internal int GameplayWatchReaction() => rng.Next(4) == 0 ? (201 + rng.Next(3)) : (11 + rng.Next(5));
        /// <summary>FUN_004e9c84: while watching Kung-Fu+ (!Assisted &amp;&amp; !Change), cheers with cat 0x12 (75% when HP &lt; 6 else 50%).</summary>
        internal int KungWatchReaction(int playerHp) =>
            rng.Next(100) < (playerHp < 6 ? 75 : 50) ? PinchChatter() : IdleChatter();
        internal int TouchReactionSelector() => 181 + Off5[Personality];
        internal int PinchChatter() { AddStress(-2); return 281 + Off3[Personality]; }
        internal int DangerWarning() { AddStress(-1); return 171 + rng.Next(3); }
        internal int PauseIdle() => 81 + rng.Next(3);
        internal int PauseQuitPrompt() => 101 + rng.Next(3);
        internal int ResumeIdlePose() => 301 + Off3[Personality];

        internal int MatchEnded(bool won)
        {
            if (won) { AddStress(5); return 131 + Off5[Personality]; }
            AddStress(-3);
            return 31 + Off5[Personality];
        }

        internal int ApplyQnaDelta(int option, int baseSelector)
        {
            if (option < 0) AddStress(10);      // ev 16: +5 table +5 direct
            else if (option == 0) AddStress(-5); // ev 14: -2 table -3 direct
            else if (option == 1) AddStress(1);  // ev 15: +2 table -1 direct
            else AddStress(0);                   // ev 15: +2 table -2 direct
            return baseSelector;
        }

        /// <summary>FUN_004ea900: 30% chance on portrait touch -> ev 17 (181..185).</summary>
        internal int TryTouch() => rng.Next(100) < 30 ? 181 + Off5[Personality] : 0;

        internal int PazzleBigChain() { AddStress(-2); return 191 + rng.Next(5); }

        internal int TwinPowerup(int selector)
        {
            if (selector == 213 || selector == 214) AddStress(-3);
            else if (selector == 211 || selector == 212) AddStress(-2);
            else AddStress(-1);
            return selector;
        }

        internal int TwinAskLoan() => 221 + rng.Next(3);

        internal int TwinLoanReply(int action)
        {
            if (action > 0) { AddStress(-15); return 231; }
            if (action == 0) { AddStress(25); RefusedLoan = true; return 232; }
            AddStress(15);
            return 161 + rng.Next(3);
        }

        internal int TwinBorrowFromPartner()
        {
            AddStress(8);
            return 241 + rng.Next(3);
        }

        internal int KungHandoffTimeout()
        {
            AddStress(3);
            return 41 + rng.Next(5);
        }

        internal bool CanTriggerMiracle(int slot) =>
            slot >= 0 && slot < miracleSlots.Length && miracleSlots[slot] && !Chanting && !Unplugged;

        internal int TryStartMiracle(int slot, bool forcePrank = false)
        {
            if (!CanTriggerMiracle(slot)) return 0;
            miracleSlots[slot] = false;
            PendingSlot = slot;
            PendingForcePrank = forcePrank;
            ChantTicks = 150;
            return 111 + Off5[Personality];
        }

        internal bool StepTimers(int ticks60Hz, out int resolvedSlot, out bool isPrank, out int speechSelector)
        {
            resolvedSlot = -1;
            isPrank = false;
            speechSelector = 0;
            if (BannerTicks > 0) BannerTicks = Math.Max(0, BannerTicks - ticks60Hz);
            if (BlackoutTicks > 0) BlackoutTicks = Math.Max(0, BlackoutTicks - ticks60Hz);
            if (EnrageTicks > 0) EnrageTicks = Math.Max(0, EnrageTicks - ticks60Hz);
            if (ChantTicks <= 0) return false;
            ChantTicks = Math.Max(0, ChantTicks - ticks60Hz);
            if (ChantTicks > 0) return false;

            resolvedSlot = PendingSlot;
            PendingSlot = -1;
            isPrank = PendingForcePrank || rng.Next(100) < Stress;
            PendingForcePrank = false;
            LastMiracleWasPrank = isPrank;
            BannerTicks = 110;
            speechSelector = 121 + rng.Next(6);
            return true;
        }

        internal void TriggerBlackout(string title = "赌气恶作剧：遮住屏幕！")
        {
            BlackoutTicks = 240;
            LastMiracleTitle = title;
        }

        internal void TriggerEnrage(int ticks, string title)
        {
            EnrageTicks = Math.Max(EnrageTicks, ticks);
            LastMiracleTitle = title;
        }

        internal void TriggerUnplug(string title = "赌气恶作剧：拔掉街机电源！")
        {
            Unplugged = true;
            UnpluggedExitTicks60 = 60; // FUN_005054c8 / FUN_00504eec: 60 frames (0x3c) black hold before white fade-out exit
            LastMiracleTitle = title;
        }

        internal bool StepUnplugExit(int ticks60Hz)
        {
            if (!Unplugged) return false;
            if (UnpluggedExitTicks60 > 0)
                UnpluggedExitTicks60 = Math.Max(0, UnpluggedExitTicks60 - Math.Max(0, ticks60Hz));
            return UnpluggedExitTicks60 == 0;
        }

        internal void SkipUnplugExit()
        {
            if (Unplugged) UnpluggedExitTicks60 = 0;
        }

        internal void NoteMiracleTitle(string title) => LastMiracleTitle = title;
        internal int NextRandom(int max) => rng.Next(max);
    }
}
