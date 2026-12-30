#if UNITY_EDITOR
using System;
using System.IO;
using UnityEngine;
using LovePlus.Scenario;

namespace LovePlus.Demo.Bee
{
    public static class TwinFlightSmoke
    {
        static void Check(bool ok,string message)
        {
            if(!ok) throw new InvalidOperationException(message);
        }

        static void TestConversation()
        {
            var chat=new TwinConversation(3);
            var seen=new System.Collections.Generic.HashSet<int>();
            for(int i=0;i<1799;i++) Check(chat.Check(false)==0,"Early question");
            for(int i=0;i<10;i++)
            {
                int q=chat.Check(true);
                Check(q>=21 && q<=30 && seen.Add(q),"Invalid or repeated question");
                Check(chat.Check(true)==0,"Overlapping questions");
                for(int j=0;j<134;j++) Check(chat.TickAnswer()==0,"Early timeout");
                int option=i%4;
                int reaction=option==3?chat.TickAnswer():chat.Answer(option);
                Check(reaction/10==(option==3?16:option==0?14:15),"Incorrect response");
                Check(!chat.Asking && chat.Answer(0)==0,"Duplicate response");
            }
        }

        static void TestStandings()
        {
            int[] board={900,800,700,600,500,400,300,200,100,50};
            Check(TwinHost.InsertScore(board,55)==0 && board[9]==50,"Outside the top nine");
            Check(TwinHost.InsertScore(board,100)==9 && board[9]==100,"Ninth place");
            Check(TwinHost.InsertScore(board,500)==5 && board[5]==500,"Tied placement");
            Check(TwinHost.InsertScore(board,1000)==1 && board[1]==900,"New high score");
        }

        static void TestPortraitFallbackAndLandscapePipGeometry()
        {
            foreach (float u in new[] { 1f, 2f })
            {
                // 1. Issue #36 regression: Portrait-locked 1080x2640 (9:22 foldable), 1080x1920 (9:16), and 1536x2048 (3:4)
                // must cleanly stack Top HUD -> Game viewport -> Centered 4:3 Girlfriend PiP -> Lower controller pad with zero overlap.
                var portraitCases = new[]
                {
                    (w: 1080f, h: 2640f, safe: new Rect(0f, 42f, 1080f, 2502f)),
                    (w: 1080f, h: 1920f, safe: new Rect(0f, 0f, 1080f, 1920f)),
                    (w: 1536f, h: 2048f, safe: new Rect(0f, 24f, 1536f, 1980f)),
                };
                foreach (var c in portraitCases)
                {
                    ArcadeCompanion.ComputePortraitFallbackLayout(c.w, c.h, c.safe, u,
                        out float topHudY, out float gameCenterY, out float padCenterY, out Rect pip);
                    float hudBottomY = topHudY + 29f * u;
                    float gameTopY = gameCenterY - 120f * u;
                    float gameBottomY = gameCenterY + 120f * u;
                    float dpadTopY = padCenterY - 39.5f * u;
                    Check(hudBottomY <= gameTopY - 4f * u, "Portrait fallback Top HUD overlapped game viewport.");
                    Check(pip.yMin >= gameBottomY + 4f * u, "Portrait fallback Girlfriend PiP overlapped game viewport.");
                    Check(Mathf.Abs(pip.width / pip.height - 4f / 3f) < 0.01f, "Portrait fallback Girlfriend PiP lost 4:3 aspect.");
                    Check(pip.yMax + 30f * u <= dpadTopY, "Portrait fallback Girlfriend PiP + subtitles overlapped D-pad/A/B controls.");
                }

                // 2. Normal Landscape 2640x1080 / 1920x1080 keeps flush Top-Right 4:3 PiP above A button.
                var pipLandscape = ArcadeCompanion.ComputeTopRightPipRect(2640f, 1080f, u, 14f * u);
                Check(pipLandscape.x > 100f * u && pipLandscape.y < -100f * u &&
                      Mathf.Abs(pipLandscape.width / pipLandscape.height - 4f / 3f) < 0.01f,
                    "Landscape Top-Right Girlfriend PiP regression.");
            }

            // 3. Issue #40 regression: Girlfriend cabinet unplug prank holds 60 frames (FUN_005054c8 / FUN_00504eec)
            // and reaches exit readiness automatically or via SkipUnplugExit() without restarting a round.
            var companionState = new MgCompanionState(2, 0, 123);
            companionState.TriggerUnplug();
            Check(companionState.Unplugged && companionState.UnpluggedExitTicks60 == 60, "Unplug initial 60-frame timer");
            for (int f = 0; f < 59; f++)
                Check(!companionState.StepUnplugExit(1), "Unplug exited before 60 frames");
            Check(companionState.StepUnplugExit(1), "Unplug did not auto-exit at 60 frames");
            companionState.ResetSession();
            companionState.TriggerUnplug();
            companionState.SkipUnplugExit();
            Check(companionState.StepUnplugExit(0), "SkipUnplugExit did not immediately satisfy unplug exit");
        }

        static void TestMenu()
        {
            var state=new ScenarioGameState();
            var special=new LovePlusLoverSpecialItemState(state);
            special.InitializeNewSave();
            Check(!System.Linq.Enumerable.Contains(LovePlusLoverMiniGameMenu.Read(state,out _),1),"Locked solo");
            special.Acquire(0x91);
            Check(System.Linq.Enumerable.Contains(LovePlusLoverMiniGameMenu.Read(state,out _),1),"Unlocked solo");
        }

        static TwinStage[] CreateSyntheticStages()
        {
            byte[] rows=new byte[64];
            byte[] patterns=new byte[30];
            byte[] MakeEvents(int bossTick)
            {
                using var ms=new MemoryStream();
                using var w=new BinaryWriter(ms);
                w.Write(2);
                // Entry 0 MUST be Kind 2 (Boss), consumed last because events are read backwards.
                w.Write(bossTick); w.Write(2); w.Write(0); w.Write(120);
                // Entry 1: Cloud at tick 5
                w.Write(5); w.Write(0); w.Write(0); w.Write(120);
                return ms.ToArray();
            }
            var stages=new TwinStage[5];
            for(int s=1;s<=5;s++)
            {
                byte[] ev=MakeEvents(40);
                stages[s-1]=new TwinStage(s,rel=>rel.EndsWith(".twbpat")?patterns:rel.Contains("EventTable")?ev:rows);
            }
            return stages;
        }

        static void TestCompanionScriptVm()
        {
            const string irJson = @"{
              ""schema"": ""loveplus-scenario-ir-v6"",
              ""source"": ""t134"",
              ""objects"": [{
                ""index"": 0,
                ""local_storage_size"": 4,
                ""local_descriptors"": [{ ""descriptor_type"": 68, ""index"": 0, ""offset"": 1032, ""value"": 0 }],
                ""route"": { ""dispatch_route_high"": 335578655, ""dispatch_route_low"": 1073741824 },
                ""entry_points"": [
                  { ""selector"": 0, ""target"": ""L_init"" },
                  { ""selector"": 1, ""target"": ""L_greet"" },
                  { ""selector"": 21, ""target"": ""L_qna"" },
                  { ""selector"": 221, ""target"": ""L_loan"" },
                  { ""selector"": 301, ""target"": ""L_pose"" },
                  { ""selector"": 1000, ""target"": ""L_exit"" }
                ],
                ""blocks"": [
                  {
                    ""label"": ""L_init"",
                    ""operations"": [
                      { ""op"": ""slot_write"", ""domain"": ""local"", ""slot"": 0, ""value"": { ""kind"": ""constant"", ""value"": 1 } },
                      { ""op"": ""call_native"", ""function_id"": 50, ""argument_count"": 1, ""arguments"": [{ ""push_index"": 0, ""argument_from_top"": 0, ""value"": { ""kind"": ""constant"", ""value"": 1303 } }] },
                      { ""op"": ""call_native"", ""function_id"": 53, ""argument_count"": 1, ""arguments"": [{ ""push_index"": 0, ""argument_from_top"": 0, ""value"": { ""kind"": ""constant"", ""value"": 0 } }] }
                    ],
                    ""terminator"": { ""op"": ""fallthrough"", ""target"": ""L_loop"", ""fallthrough"": ""L_loop"" }
                  },
                  {
                    ""label"": ""L_loop"",
                    ""operations"": [
                      { ""op"": ""slot_snapshot"", ""domain"": ""local"", ""slot"": 0, ""source_offsets"": [1212] }
                    ],
                    ""state_out"": {
                      ""accumulator"": { ""kind"": ""slot_read"", ""domain"": ""local"", ""slot"": 0, ""source_offset"": 1212 },
                      ""condition_flag"": { ""kind"": ""truthy"", ""source_offset"": 1216, ""value"": { ""kind"": ""slot_read"", ""domain"": ""local"", ""slot"": 0, ""source_offset"": 1212 } }
                    },
                    ""terminator"": {
                      ""op"": ""jump_if"", ""sense"": ""false"", ""source_offset"": 1218,
                      ""condition"": { ""kind"": ""truthy"", ""source_offset"": 1216, ""value"": { ""kind"": ""slot_read"", ""domain"": ""local"", ""slot"": 0, ""source_offset"": 1212 } },
                      ""target"": ""L_done"", ""fallthrough"": ""L_wait""
                    }
                  },
                  {
                    ""label"": ""L_wait"",
                    ""operations"": [{ ""op"": ""call_native"", ""function_id"": 558, ""argument_count"": 0, ""arguments"": [] }],
                    ""terminator"": { ""op"": ""jump"", ""target"": ""L_loop"" }
                  },
                  {
                    ""label"": ""L_done"",
                    ""operations"": [],
                    ""terminator"": { ""op"": ""return"", ""value"": { ""kind"": ""constant"", ""value"": 0 } }
                  },
                  {
                    ""label"": ""L_greet"",
                    ""operations"": [
                      { ""op"": ""call_native"", ""function_id"": 50, ""argument_count"": 1, ""arguments"": [{ ""push_index"": 0, ""argument_from_top"": 0, ""value"": { ""kind"": ""constant"", ""value"": 1305 } }] },
                      { ""op"": ""call_native"", ""function_id"": 53, ""argument_count"": 1, ""arguments"": [{ ""push_index"": 0, ""argument_from_top"": 0, ""value"": { ""kind"": ""constant"", ""value"": 2 } }] },
                      { ""op"": ""call_native"", ""function_id"": 52, ""argument_count"": 1, ""arguments"": [{ ""push_index"": 0, ""argument_from_top"": 0, ""value"": { ""kind"": ""constant"", ""value"": 1304 } }] },
                      { ""op"": ""call_native"", ""function_id"": 54, ""argument_count"": 1, ""arguments"": [{ ""push_index"": 0, ""argument_from_top"": 0, ""value"": { ""kind"": ""constant"", ""value"": 1 } }] },
                      { ""op"": ""dispatch_id"", ""dispatch_id"": 0 }
                    ],
                    ""terminator"": { ""op"": ""return"", ""value"": { ""kind"": ""constant"", ""value"": 0 } }
                  },
                  {
                    ""label"": ""L_qna"",
                    ""operations"": [
                      { ""op"": ""call_native"", ""function_id"": 50, ""argument_count"": 1, ""arguments"": [{ ""push_index"": 0, ""argument_from_top"": 0, ""value"": { ""kind"": ""constant"", ""value"": 179 } }] },
                      { ""op"": ""call_native"", ""function_id"": 53, ""argument_count"": 1, ""arguments"": [{ ""push_index"": 0, ""argument_from_top"": 0, ""value"": { ""kind"": ""constant"", ""value"": 5 } }] },
                      { ""op"": ""dispatch_id"", ""dispatch_id"": 1 },
                      { ""op"": ""dispatch_id_group"", ""dispatch_ids"": [2, 3, 4] },
                      { ""op"": ""slot_snapshot"", ""domain"": ""argument"", ""slot"": 0, ""source_offsets"": [1956] }
                    ],
                    ""state_out"": {
                      ""accumulator"": { ""kind"": ""slot_read"", ""domain"": ""argument"", ""slot"": 0, ""source_offset"": 1956 },
                      ""condition_flag"": { ""kind"": ""binary"", ""operator"": ""equal"", ""left"": { ""kind"": ""slot_read"", ""domain"": ""argument"", ""slot"": 0, ""source_offset"": 1956 }, ""right"": { ""kind"": ""constant"", ""value"": 1 } }
                    },
                    ""terminator"": {
                      ""op"": ""jump_if"", ""sense"": ""false"", ""source_offset"": 1970,
                      ""condition"": { ""kind"": ""binary"", ""operator"": ""equal"", ""left"": { ""kind"": ""slot_read"", ""domain"": ""argument"", ""slot"": 0, ""source_offset"": 1956 }, ""right"": { ""kind"": ""constant"", ""value"": 1 } },
                      ""target"": ""L_qna_ret"", ""fallthrough"": ""L_qna_ret""
                    }
                  },
                  {
                    ""label"": ""L_qna_ret"",
                    ""operations"": [],
                    ""terminator"": { ""op"": ""return"", ""value"": { ""kind"": ""constant"", ""value"": 0 } }
                  },
                  {
                    ""label"": ""L_loan"",
                    ""operations"": [
                      { ""op"": ""call_native"", ""function_id"": 50, ""argument_count"": 1, ""arguments"": [{ ""push_index"": 0, ""argument_from_top"": 0, ""value"": { ""kind"": ""constant"", ""value"": 701 } }] },
                      { ""op"": ""dispatch_id"", ""dispatch_id"": 5 },
                      { ""op"": ""dispatch_id_group"", ""dispatch_ids"": [6, 7] }
                    ],
                    ""terminator"": { ""op"": ""return"", ""value"": { ""kind"": ""constant"", ""value"": 0 } }
                  },
                  {
                    ""label"": ""L_pose"",
                    ""operations"": [
                      { ""op"": ""call_native"", ""function_id"": 50, ""argument_count"": 1, ""arguments"": [{ ""push_index"": 0, ""argument_from_top"": 0, ""value"": { ""kind"": ""constant"", ""value"": 1304 } }] },
                      { ""op"": ""call_native"", ""function_id"": 53, ""argument_count"": 1, ""arguments"": [{ ""push_index"": 0, ""argument_from_top"": 0, ""value"": { ""kind"": ""constant"", ""value"": 3 } }] }
                    ],
                    ""terminator"": { ""op"": ""return"", ""value"": { ""kind"": ""constant"", ""value"": 0 } }
                  },
                  {
                    ""label"": ""L_exit"",
                    ""operations"": [
                      { ""op"": ""slot_write"", ""domain"": ""local"", ""slot"": 0, ""value"": { ""kind"": ""constant"", ""value"": 0 } }
                    ],
                    ""terminator"": { ""op"": ""return"", ""value"": { ""kind"": ""constant"", ""value"": 0 } }
                  }
                ]
              }]
            }";
            var irDoc=ScenarioIrDocument.FromJson(irJson);
            var defZero=new ScenarioExpression { kind="constant", value=0L };
            int nextOff=100;
            foreach(var blk in irDoc.objects[0].blocks)
            {
                blk.state_out ??= new ScenarioBlockState { accumulator=defZero, condition_flag=defZero };
                foreach(var op in blk.operations)
                    if(op.source_offsets==null || op.source_offsets.Length==0)
                        op.source_offsets=new[] { nextOff+=4 };
            }
            var rawTexts=new[] { "高岭", "准备开始吧！", "喜欢这个游戏吗？", "喜欢", "一般", "无所谓", "能借我一架备机吗？", "借给你", "不借" };
            var texts=new SceneDataText[rawTexts.Length];
            for(int i=0;i<rawTexts.Length;i++) texts[i]=new SceneDataText { id="t"+i, index=i, value=rawTexts[i] };
            var sceneObj=new SceneDataObject
            {
                index=0,
                id="lp2:script:t134#0",
                texts=texts,
                records=new[]
                {
                    new SceneDataRecord { id="r0", index=0, kind="dialogue", speaker_text_index=0, dialogue_text_index=1, values=new[] { new SceneDataValue { voice=new SceneDataVoice { voice_id=12345 } } } },
                    new SceneDataRecord { id="r1", index=1, kind="dialogue", speaker_text_index=0, dialogue_text_index=2, values=new[] { new SceneDataValue { voice=new SceneDataVoice { voice_id=12346 } } } },
                    new SceneDataRecord { id="r2", index=2, kind="choice_option", option_text_index=3 },
                    new SceneDataRecord { id="r3", index=3, kind="choice_option", option_text_index=4 },
                    new SceneDataRecord { id="r4", index=4, kind="choice_option", option_text_index=5 },
                    new SceneDataRecord { id="r5", index=5, kind="dialogue", speaker_text_index=0, dialogue_text_index=6 },
                    new SceneDataRecord { id="r6", index=6, kind="choice_option", option_text_index=7 },
                    new SceneDataRecord { id="r7", index=7, kind="choice_option", option_text_index=8 },
                }
            };
            var sceneDoc=new SceneDataDocument { schema="loveplus-scene-data-v1", id="lp2:script:t134", objects=new[] { sceneObj } };

            using var vm=new CompanionScriptVm(irDoc, sceneDoc);
            Check(vm.WaitingForScriptCall, "VM did not reach initial 558 wait");

            Check(vm.TryInvokeSelector(1, true, out var greet) && greet.Text=="准备开始吧！" &&
                greet.Voice==12345u && greet.Motion==1305u && greet.ReturnMotion==1304u, "VM dialogue selector 1");
            vm.CompleteDialogue();
            Check(vm.WaitingForScriptCall, "VM did not return to 558 loop after dialogue");

            Check(vm.TryInvokeSelector(21, true, out var qna) && vm.WaitingForChoice &&
                qna.Text=="喜欢这个游戏吗？" && qna.Options.Length==3 && qna.Options[0]=="喜欢", "VM 3-choice Q&A selector 21");
            vm.ReplyChoice(0);
            Check(vm.WaitingForScriptCall, "VM did not return to 558 loop after Q&A reply");

            Check(vm.TryInvokeSelector(221, true, out var loan) && vm.WaitingForChoice &&
                loan.Options.Length==2 && loan.Options[0]=="借给你" && loan.Options[1]=="不借", "VM 2-choice Loan selector 221");
            vm.ReplyChoice(1);
            Check(vm.WaitingForScriptCall, "VM did not return to 558 loop after Loan reply");

            Check(vm.TryInvokeSelector(301, true, out var pose) && string.IsNullOrEmpty(pose.Text) && pose.Motion==1304u, "VM voiceless pose selector 301");
            vm.CompleteDialogue();
            Check(vm.WaitingForScriptCall, "VM did not stay on 558 loop after voiceless pose 301");

            Check(vm.TryInvokeSelector(1, true, out var greet2) && greet2.Text=="准备开始吧！", "VM dialogue selector 1 after 301");
            vm.CompleteDialogue();

            Check(vm.Retire() && vm.IsCompleted, "VM formal exit selector 1000 did not complete runtime");
        }

        static void TestFormationsGroundPrizesAndLoops()
        {
            var stages=CreateSyntheticStages();
            var tracks=new System.Collections.Generic.List<int>();
            var flight=new TwinFlight(stages,0,17);
            flight.Music=t=>tracks.Add(t);
            for(int i=0;i<90;i++) flight.Step(default);
            Check(flight.State==TwinFlight.Phase.Flying,"Synthetic stage flying");

            // 1. Side-by-Side hand-hold formation -> piercing Fireball Wave (Life == 2)
            flight.Players[0].X=100; flight.Players[0].Y=180;
            flight.Players[1].X=112; flight.Players[1].Y=182;
            flight.Step(new TwinFlight.Pad{Shoot=true});
            Check(flight.Formation==TwinFlight.JoinFormation.SideBySide,"SideBySide join");
            flight.Players[0].Cool=0;
            flight.Step(new TwinFlight.Pad{Shoot=true});
            var fireballs=flight.Items.FindAll(it=>it.K==TwinFlight.Kind.Shot && it.Life==2);
            Check(fireballs.Count>=2,"SideBySide piercing Fireball Wave");

            // Break join with bomb, wait joinCooldown, then test Stacked vertical overlap -> 8-way Star Burst
            flight.Step(new TwinFlight.Pad{Bomb=true});
            Check(!flight.Joined,"Bomb breaks join");
            for(int i=0;i<52;i++) flight.Step(default);
            flight.Items.RemoveAll(it=>it.K==TwinFlight.Kind.Shot);
            flight.Players[0].X=120; flight.Players[0].Y=170; flight.Players[0].Cool=0;
            flight.Players[1].X=121; flight.Players[1].Y=181;
            flight.Step(default);
            Check(flight.Formation==TwinFlight.JoinFormation.Stacked,"Stacked vertical join");
            flight.Players[0].Cool=0;
            flight.Step(new TwinFlight.Pad{Shoot=true});
            var starShots=flight.Items.FindAll(it=>it.K==TwinFlight.Kind.Shot && it.Owner==2);
            Check(starShots.Count>=8,"Stacked 8-Way Star Burst");

            // 2. Ground 25-kill deterministic cycle (6 -> 3-Way clip 2, 15 -> Miracle Star clip 4, 25 -> Milk 1UP clip 1)
            var solo=new TwinFlight(stages,-1,99);
            var soloTracks=new System.Collections.Generic.List<int>();
            solo.Music=t=>soloTracks.Add(t);
            for(int i=0;i<90;i++) solo.Step(default);
            var prizeTypes=new System.Collections.Generic.List<int>();
            for(int k=1;k<=25;k++)
            {
                solo.Items.Clear();
                solo.Items.Add(new TwinFlight.Item{K=TwinFlight.Kind.Ground,X=120,Y=140,Age=5,Life=1});
                var b=new TwinFlight.Item{K=TwinFlight.Kind.Bomb,X=120,Y=140,Age=18,Owner=0};
                solo.Items.Add(b);
                solo.Step(default);
                var prize=solo.Items.Find(it=>it.K==TwinFlight.Kind.Prize);
                Check(prize!=null,"Ground kill dropped prize "+k);
                prizeTypes.Add(prize.Type);
            }
            Check(prizeTypes[5]==2 && prizeTypes[14]==4 && prizeTypes[24]==1,"25-kill ground prize cycle (3-Way @ 6, Star @ 15, Milk @ 25)");

            // Picking up 3-Way (Type 2) switches BGM to Power-Up Track 5
            solo.Items.Clear();
            solo.Items.Add(new TwinFlight.Item{K=TwinFlight.Kind.Prize,Type=2,X=solo.Players[0].X,Y=solo.Players[0].Y,Age=2});
            solo.Step(default);
            Check(solo.Players[0].Gun==3 && soloTracks.Contains(5),"3-Way pickup & Track 5 Power-Up BGM");

            // Red Bell (Type 4) grants Shield=16 and spawns 8 bouncing bonus Eggs (Layout 10 Pic_Egg)
            solo.Items.Clear();
            solo.Items.Add(new TwinFlight.Item{K=TwinFlight.Kind.Bell,Type=4,X=solo.Players[0].X,Y=solo.Players[0].Y,Age=2});
            solo.Step(default);
            Check(solo.Players[0].Shield==16 && solo.Items.FindAll(it=>it.K==TwinFlight.Kind.Egg).Count==8,
                "Red Bell spawns 8 bonus Eggs");

            // Losing both arms summons once-per-game Ambulance (Kind.Rescue + SE 13) which restores Arms=2
            var soloCues=new System.Collections.Generic.List<int>();
            solo.Sound=c=>soloCues.Add(c);
            solo.Players[0].Shield=0; solo.Players[0].Invincible=0; solo.Players[0].Arms=1;
            solo.Items.Clear();
            solo.Items.Add(new TwinFlight.Item{K=TwinFlight.Kind.Bullet,X=solo.Players[0].X+6f,Y=solo.Players[0].Y,Age=2});
            solo.Step(default);
            var amb=solo.Items.Find(it=>it.K==TwinFlight.Kind.Rescue);
            Check(solo.Players[0].Arms==0 && amb!=null && soloCues.Contains(13),"Ambulance spawned with siren SE 13");
            amb.X=solo.Players[0].X; amb.Y=solo.Players[0].Y;
            solo.Step(default);
            Check(solo.Players[0].Arms==2,"Ambulance restores both arms");

            // 3. Stage 5 clear -> Phase.Won (Track 10) -> StartNextLoop() -> LoopCount == 1 & higher Difficulty
            var endGame=new TwinFlight(stages,-1,77,startStage:5,invulnerable:true);
            int baseDiff=endGame.Difficulty;
            endGame.Music=t=>soloTracks.Add(t);
            for(int i=0;i<400 && endGame.State!=TwinFlight.Phase.Won;i++)
            {
                var boss=endGame.Items.Find(it=>it.K==TwinFlight.Kind.Boss);
                if(boss!=null) boss.Life=1;
                endGame.Step(new TwinFlight.Pad{Shoot=true,X=boss!=null?Math.Sign(boss.X-endGame.Players[0].X):0});
            }
            Check(endGame.State==TwinFlight.Phase.Won && soloTracks.Contains(8) && soloTracks.Contains(9) && soloTracks.Contains(10),
                "Boss Track 8 -> Clear Track 9 -> Victory Track 10");
            endGame.StartNextLoop();
            Check(endGame.LoopCount==1 && endGame.Stage.Number==1 && endGame.Difficulty>baseDiff-10,"Loop 2+ started with scaled difficulty");
        }

        internal static void RunRules()
        {
            TestConversation();
            TestMenu();
            TestStandings();
            TestCompanionScriptVm();
            TestFormationsGroundPrizesAndLoops();
        }

        public static void Run()
        {
            RunRules();
            string path=Environment.GetEnvironmentVariable("TWIN_TEST_PACK");
            if(string.IsNullOrEmpty(path) && string.IsNullOrEmpty(LovePlus.Content.LovePlusResources.ActiveRomDirectoryPath))
            {
                string root=Environment.GetEnvironmentVariable("TWIN_TEST_ROOT") ?? Environment.GetEnvironmentVariable("KUNG_TEST_ROOT");
                if(!string.IsNullOrEmpty(root))
                {
                    var mount=LovePlus.Content.LovePlusResources.Mount(root);
                    while(mount.MoveNext()) {}
                }
            }
            using(var art=new TwinArt())
            {
                if(!string.IsNullOrEmpty(path) && File.Exists(path)) art.Load(path);
                else if(!art.TryLoadFromMountedRom())
                    throw new FileNotFoundException("Mount rom/ or set TWIN_TEST_PACK to a private supplement");
                if(!string.IsNullOrEmpty(LovePlus.Content.LovePlusResources.ActiveRomDirectoryPath))
                    Check(art.HasArcadeFont,"Shared 8x8 arcade font loaded from mounted rom/");
                for(int girl=-1;girl<3;girl++)
                {
                    var flight=new TwinFlight(art.Stages,girl,23);
                    int levels=0;
                    for(int i=0;i<60000 && flight.State!=TwinFlight.Phase.Won;i++)
                    {
                        foreach(var p in flight.Players) p.Invincible=100;
                        var boss=flight.Items.Find(it=>it.K==TwinFlight.Kind.Boss);
                        if(boss!=null && flight.Stage.Number!=levels)
                        {
                            levels++;
                            Check(flight.Stage.Number==levels,"Skipped a stage");
                            int hp=levels==1?40:levels==2?50:60;
                            Check(boss.Life==(girl<0?hp:hp*3/2),"Boss health");
                        }
                        flight.Step(new TwinFlight.Pad{Shoot=true,Bomb=true,X=Math.Sign((boss?.X??120)-flight.Players[0].X)});
                        Check(flight.Items.Count<500,"Object count");
                    }
                    Check(flight.State==TwinFlight.Phase.Won && levels==5,"Stage progression");
                }
                for(int girl=-1;girl<3;girl++)
                for(int stage=1;stage<=5;stage++)
                foreach(bool protect in new[]{false,true})
                {
                    var trial=new TwinFlight(art.Stages,girl,23,stage,protect);
                    Check(trial.Stage.Number==stage && trial.Pair==(girl>=0),"Test setup");
                    for(int i=0;i<91;i++) trial.Step(default);
                    foreach(var pilot in trial.Players)
                    {
                        pilot.Invincible=0;
                        trial.Items.Add(new TwinFlight.Item{K=TwinFlight.Kind.Bullet,X=pilot.X,Y=pilot.Y});
                    }
                    trial.Step(default);
                    foreach(var pilot in trial.Players)
                        Check(pilot.Stock==(protect?2:1),"Test damage");
                }
                var g=new TwinFlight(art.Stages,0,2);
                Check(g.PreferredBell(g.Players[1])==4,"Shield preference");
                g.Players[1].Shield=3;
                Check(g.PreferredBell(g.Players[1])==-1,"Accept coloured bells");
                g.Players[1].Shield=0;
                var rinko=new TwinFlight(art.Stages,1,12);
                var wing=rinko.Players[1];
                Check(rinko.PreferredBell(wing)==2,"Speed preference");
                wing.Speed=3;
                Check(rinko.PreferredBell(wing)==3,"Clone preference");
                wing.Clone=true;
                Check(rinko.PreferredBell(wing)==-1,"Clone already active");
                wing.Gun=1;
                Check(rinko.PreferredBell(wing)==1,"Gun preference");
                var bell=new TwinFlight.Item();
                for(int i=1;i<=31;i++)
                {
                    g.RingBell(bell,2,1);
                    Check(bell.Type==(i==5?2:i==10?1:i==15?3:i==20?4:i>=30?5:0),"Bell hit "+i);
                }
                Check(bell.Dead && g.Players[0].Score==7500 && g.Players[1].Score==7500,"Shared points");
                g.Award(0,42500);
                Check(g.Players[0].Stock==3,"Extra life");
                g.Players[1].Stock=-1;
                g.LoanTime=150; g.Lend(true);
                Check(g.Players[0].Stock==2 && g.Players[1].Stock==0,"Loan");
                var solo=new TwinFlight(art.Stages,-1,42);
                for(int i=0;i<30000 && solo.State!=TwinFlight.Phase.Lost;i++) solo.Step(default);
                Check(solo.State==TwinFlight.Phase.Lost,"Defeat");
            }
            TestPortraitFallbackAndLandscapePipGeometry();
            Debug.Log("TWIN_FLIGHT_SMOKE_OK");
        }
    }
}
#endif
