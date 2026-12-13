#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
namespace LovePlus.Scenario.Editor
{
    public static class ScriptBackgroundNameSmokeTest
    {
        public static int Verify(string root)
        {
            var document=JObject.Parse(File.ReadAllText(Path.Combine(root,"tools/data/script_background_name_native.json")));
            var count=0;
            foreach(var row in document["rows"])
            {
                var commands=new NativeCommandRegistry();var state=new ScenarioGameState();var calls=new List<short>();var names=new List<int>();
                LovePlusScriptBackgroundNameCommands.Configure(commands,selector=>{calls.Add(selector);return selector;},names.Add,()=>(bool)row["present"]);
                var runtime=new ScenarioRuntime(state,commands);
                var result=LoverDateScriptSmokeTest.Execute(runtime,LoverDateScriptSmokeTest.Call(1148,row["args"].ToObject<uint[]>()));
                var expected=row["calls"].ToObject<uint[]>().Select(value=>unchecked((short)value));
                if(result!=(uint)row["result"] || !calls.SequenceEqual(expected) || !names.SequenceEqual(calls.Select(value=>(int)value)))
                    throw new InvalidOperationException("Original1148 display dispatch differs: "+row);
                count++;
            }
            return count + VerifyBoundCaption();
        }

        private static int VerifyBoundCaption()
        {
            var captured = new DateTime(2012, 7, 22, 20, 0, 0);
            var names = new List<int>();
            var resolved = new List<(short, bool, DateTime?)>();
            var hasCaption = true;
            var commands = LovePlusNativeCommands.CreateDefault(null);
            LovePlusScriptBackgroundNameCommands.ConfigureForProcess(commands,
                (selector, generated, clock) => { resolved.Add((selector, generated, clock)); return selector; },
                names.Add, () => hasCaption);
            var runtime = new ScenarioRuntime(new ScenarioGameState(), commands);
            var process = new LovePlusLoverScriptProcessState(launchResourceSelector: 0);
            runtime.BindScriptInputs(captured, LovePlusPlayerProfile.CreateDefault());
            uint Call(params uint[] args) =>
                LoverDateScriptSmokeTest.Execute(runtime, LoverDateScriptSmokeTest.Call(1148, args));

            if (Call(468) != 1 || names.Count != 0)
                throw new InvalidOperationException("1148 needs a live Process.");
            runtime.LoverScriptProcess = process;
            if (Call() != 0 || Call(1, 2, 0x123401d4) != 3 || Call(11092) != 1 || Call(0xffffffff) != 1)
                throw new InvalidOperationException("1148 lost the native arity.");
            process.BackgroundNameEnabled = false;
            Call(2);
            process.BackgroundNameEnabled = true;
            hasCaption = false;
            Call(2);
            if (!resolved.SequenceEqual(new (short, bool, DateTime?)[] {
                    (483, false, captured), (11116, true, captured), (-1, false, captured)
                }) || !names.SequenceEqual(new[] { 483, 11116, -1 }))
                throw new InvalidOperationException("1148 selector, captured clock or subtitle gates differ.");
            return 7;
        }

        public static void RunFromCommandLine()=>UnityEngine.Debug.Log("SCRIPT_BACKGROUND_NAME_PASS checks="+Verify(Directory.GetCurrentDirectory()));
    }
}
#endif
