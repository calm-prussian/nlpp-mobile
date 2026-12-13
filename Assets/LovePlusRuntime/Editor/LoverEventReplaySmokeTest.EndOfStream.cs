using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static partial class LoverEventReplaySmokeTest
    {
        public static void RunRegressionsFromCommandLine()
        {
            RunFromCommandLine();
            VerifyOutingLevelRecords();
            LoverOrdinaryEventSmokeTest.RunFromCommandLine();
            Debug.Log(LoverDateReplayHostSmokeTest.RunChecks());
            MovieEventSmokeTest.RunNativeParityFromCommandLine();
        }

        private static void VerifySkippedDescriptor(int girl)
        {
            var source = LovePlusLoverDateArchive.CreateNew(); var root = source.BeginRecord();
            var writer = new LovePlusLoverEventArchiveWriter(source);
            writer.Start(RootToken, 2, 17);
            writer.Coordinate(12); writer.Show(Appearance(girl, 1).ToNativeDescriptor());
            writer.AppendSelectedToken(ChildToken); writer.Show(Appearance(girl, 2).ToNativeDescriptor());
            writer.AppendSelectedToken(ChildToken); writer.Coordinate(12); writer.Show(Appearance(girl, 3).ToNativeDescriptor());
            using (var fixture = Fixture.Create(girl, source, root, 0))
            {
                var applied = new List<uint>(); var normal = 0; var commands = Commands();
                commands.Register(33, c => { normal++; return ScenarioCommandResult.Completed((uint)c.Arguments.Count); }, replace: true);
                var vm = new ScenarioRuntime(fixture.Session.State, commands);
                fixture.Session.Bind(commands, vm, (_, look) => applied.Add(look.Variants[0]), _ => { });
                Need(vm.Start(Object(RootToken, new[] { Call(33, 0, (uint)girl), Call(33, 1, (uint)girl), Call(33, 2, (uint)girl) }, Result(2))) ==
                    ScenarioRuntimeStatus.Completed && vm.ReturnValue == 1 && normal == 3 && applied.SequenceEqual(new uint[] { 2 }),
                    "Explicit FFFF descriptor failed, skipped normal preparation, or reused the previous override.");
                fixture.Session.Complete(vm);
            }
        }

        private static void VerifyEndOfWordsAndMovie(int girl)
        {
            var source = LovePlusLoverDateArchive.CreateNew(); var root = source.BeginRecord();
            new LovePlusLoverEventArchiveWriter(source).Start(RootToken, 2, 17);
            source.AppendWord(0xbeef);
            using (var fixture = Fixture.Create(girl, source, root, 0))
            {
                var movie = new ReplayMovieSink();
                var commands = LovePlusNativeCommands.CreateDefault(null, eventBackgroundSprite: movie);
                var ticket = new ScenarioAsyncTicket(ScenarioTicketKind.Choice, 3);
                commands.Register(65000, _ => ScenarioCommandResult.Suspended(ticket));
                var values = new List<uint>();
                commands.Register(65001, c => { values.Add(c.RequireLastArgument()); return ScenarioCommandResult.Completed(); });
                var vm = new ScenarioRuntime(fixture.Session.State, commands);
                fixture.Session.Bind(commands, vm, (_, __) => { }, _ => { });
                var script = Object(RootToken, new[] { Call(77, 0, 0x04000000), Observe(1, 0),
                    Call(77, 2, 0x04000000), Observe(3, 2), Call(65000, 4), Call(73, 5, 0), Observe(6, 5),
                    Call(3, 7), Observe(8, 7), Call(4, 9), Observe(10, 9) }, Constant(0));
                Need(vm.Start(script) == ScenarioRuntimeStatus.Suspended && values.SequenceEqual(new[] { 0xbeefu, 0u }),
                    "Original query EOF lost its initialized0 or the terminal low word.");
                Need(fixture.Session.TryReadChoice(ticket, out var value) && value == 1,
                    "Original ordinary SceneData EOF did not retain its initial1.");
                Need(vm.Resume(ticket, value) == ScenarioRuntimeStatus.Completed &&
                    values.SequenceEqual(new[] { 0xbeefu, 0u, 1u, 1u, 0u }) && movie.Starts == 1,
                    "Replay suppressed pre-gate movie output, changed arity, or borrowed Date mode bytes.");
                fixture.Session.Complete(vm);
            }

            foreach (var invalid in new ushort[] { 0, ushort.MaxValue })
            {
                source = LovePlusLoverDateArchive.CreateNew(); root = source.BeginRecord();
                new LovePlusLoverEventArchiveWriter(source).Start(RootToken, 2, 17); source.AppendWord(invalid);
                using (var fixture = Fixture.Create(girl, source, root, 0))
                {
                    var ticket = new ScenarioAsyncTicket(ScenarioTicketKind.Choice, 3);
                    var commands = Commands(); commands.Register(65000, _ => ScenarioCommandResult.Suspended(ticket));
                    var vm = new ScenarioRuntime(fixture.Session.State, commands);
                    fixture.Session.Bind(commands, vm, (_, __) => { }, _ => { });
                    Need(vm.Start(Object(RootToken, new[] { Call(65000, 0) }, Constant(0))) == ScenarioRuntimeStatus.Suspended,
                        "Invalid recorded-choice component did not suspend.");
                    Need(!fixture.Session.TryReadChoice(ticket, out _) && ReferenceEquals(ticket, vm.PendingTicket),
                        "Invalid stored choice was normalized or completed on its first poll.");
                    Need(fixture.Session.TryReadChoice(ticket, out var value) && value == 1 &&
                        fixture.Session.TryReadChoice(ticket, out var repeated) && repeated == value,
                        "The following EOF poll did not select1 once, or consumed the valid result again.");
                    Need(vm.Resume(ticket, value) == ScenarioRuntimeStatus.Completed, "Valid second poll failed to resume.");
                    fixture.Session.Complete(vm);
                }
            }
        }

        private static void VerifyRecordedPhotographQueries(int girl)
        {
            var source = LovePlusLoverDateArchive.CreateNew();
            var root = source.BeginRecord();
            var writer = new LovePlusLoverEventArchiveWriter(source);
            writer.Start(RootToken, 2, 17);
            writer.RecordQuery(1106, 0x1234beef);
            writer.RecordQuery(1112, 5);

            using var fixture = Fixture.Create(girl, source, root, 0);
            var commands = Commands();
            var values = new List<uint>();
            commands.Register(65001, context =>
            {
                values.Add(context.RequireLastArgument());
                return ScenarioCommandResult.Completed();
            });
            var vm = new ScenarioRuntime(fixture.Session.State, commands) { RejectGenericPortableCommands = true };
            fixture.Session.Bind(commands, vm, (_, __) => { }, _ => { });
            var script = Object(RootToken, new[] { Call(1106, 0), Observe(1, 0),
                Call(1112, 2), Observe(3, 2), Call(1106, 4), Observe(5, 4) }, Constant(0));
            Need(vm.Start(script) == ScenarioRuntimeStatus.Completed &&
                values.SequenceEqual(new[] { 0x1234beefu, 5u, 0u }),
                "Ordinary photograph replay lost the recorded query values or the end-of-archive default.");
            fixture.Session.Complete(vm);
        }

        private sealed class ReplayMovieSink : IScenarioEventBackgroundSpriteSink
        {
            public int Starts;
            public void StartEventBackgroundSprite(uint selector) { Starts++; }
            public void EndEventBackgroundSprite() { }
        }
    }
}
