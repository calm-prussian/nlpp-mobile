using System;
using System.Collections.Generic;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class OrdinarySceneCommandsSmokeTest
    {
        public static void RunFromCommandLine()
        {
            OrdinarySceneBackupSmokeTest.RunFromCommandLine();
            var state = new LovePlusOrdinaryScenePresentationState { CameraSelector = 17, MotionSelector = 502 };
            var calls = new List<string>();
            Func<ScenarioRuntime> bind = () =>
            {
                var commands = LovePlusNativeCommands.CreateDefault(null);
                LovePlusOrdinarySceneCommands.Bind(commands, state,
                    (selector, duration) => calls.Add("camera:" + selector + ":" + duration),
                    selector => calls.Add("motion:" + selector));
                return new ScenarioRuntime(new ScenarioGameState(), commands) { RejectGenericPortableCommands = true };
            };
            var vm = bind();
            Execute(vm, 517, 800); Require(calls.Count == 0, "Restore without backup changed presentation.");
            Execute(vm, 951, 0);
            Execute(vm, 516);
            state.CameraSelector = 63; state.MotionSelector = 465;
            Execute(vm, 518);
            Require(state.GetMode(1) == 2 && state.GetFlag(1) == 0, "518 did not update studio modes.");
            // Rebinding a stage must not discard the studio owner's backup.
            vm = bind();
            Execute(vm, 517, 1, 800);
            Require(string.Join(",", calls) == "camera:17:0,motion:502" && !state.HasBackup &&
                state.GetMode(1) == 4 && state.GetFlag(1) == 0 && state.GetMode(0) == 2 && state.GetFlag(0) == 1,
                "Replacement VM lost camera/motion/modes, changed restore order, or used arity2 as duration.");
            calls.Clear(); Execute(vm, 517); Require(calls.Count == 0, "Backup was consumed more than once.");
            state.CameraSelector = 102; state.MotionSelector = 0x10009; Execute(vm, 516);
            state.CameraSelector = 184; state.MotionSelector = 0x1000f; Execute(vm, 516);
            Execute(vm, 951, 1);
            Execute(vm, 517, uint.MaxValue);
            Require(string.Join(",", calls) == "camera:184:4000,motion:15",
                "Repeated backup did not replace the slot, motion was not truncated, or negative duration was not normalized.");
            Require(state.GetMode(1) == 4, "Restore lost the overwritten snapshot's modes.");
            Execute(vm, 951); Require(state.GetMode(1) == 4, "No-argument951 changed state.");
            Execute(vm, 951, 0, 1); Require(state.GetMode(1) == 3 && state.GetFlag(1) == 1, "951 did not read the final argument.");
            Require(new LovePlusOrdinaryScenePresentationState().HasBackup == false, "Another studio inherited a backup.");
            Debug.Log("LOVEPLUS_ORDINARY_SCENE_COMMANDS_OK: rebind, one-shot restore, overwrite, modes, arity, signed duration and motion");
        }
        private static void Execute(ScenarioRuntime vm, int id, params uint[] args)
        {
            Require(LoverDateScriptSmokeTest.Execute(vm, LoverDateScriptSmokeTest.Call(id, args)) == (uint)args.Length,
                "Studio command did not preserve the original arity accumulator.");
        }
        private static void Require(bool value, string message)
        {
            if (!value) throw new InvalidOperationException(message);
        }
    }
}
