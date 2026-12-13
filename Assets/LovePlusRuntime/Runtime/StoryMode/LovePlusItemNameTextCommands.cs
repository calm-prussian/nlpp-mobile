using System;
using System.Runtime.CompilerServices;
using System.Text;

namespace LovePlus.Scenario
{
    /// <summary>4018d4: actual ItemMaster metadata name, independently of
    /// inventory ownership. All output uses the existing global44-slot bank.</summary>
    public static class LovePlusItemNameTextCommands
    {
        public sealed class Inputs
        {
            public bool? ProcessPresent, ItemMasterPresent, TextManagerPresent, OutputPresent;
            public Func<byte, bool?> CategoryPresent;
            public Func<int?> CurrentGirl;
            public LovePlusFriendMailTextCatalog Catalog;
            public Func<ushort, ushort, string> ReadText;
            public Action<int, string> SetSlot;
            public Action Validate;
        }
        private sealed class Binding
        {
            public Inputs Input;
            public ScenarioGameState State;
            public LovePlusLoverScriptProcessState Process;
            public LovePlusLoverDateStageContext Stage;
        }
        private static readonly ConditionalWeakTable<ScenarioRuntime, Binding> bindings = new();

        public static void Bind(ScenarioRuntime runtime, Inputs input)
        {
            if (runtime == null || input == null) throw new ArgumentNullException();
            bindings.Remove(runtime);
            bindings.Add(runtime, new Binding { Input = input, State = runtime.GameState,
                Process = runtime.LoverScriptProcess ?? runtime.LoverDateStageContext?.Process,
                Stage = runtime.LoverDateStageContext });
        }

        public static bool TryGetBoundInputs(ScenarioRuntime runtime, out Inputs input)
        {
            if (runtime == null) throw new ArgumentNullException(nameof(runtime));
            if (!bindings.TryGetValue(runtime, out var binding)) { input = null; return false; }
            if (!ReferenceEquals(binding.State, runtime.GameState) ||
                !ReferenceEquals(binding.Process, runtime.LoverScriptProcess ?? runtime.LoverDateStageContext?.Process) ||
                !ReferenceEquals(binding.Stage, runtime.LoverDateStageContext) || binding.Stage?.IsDisposed == true ||
                binding.Process?.Kvs.IsDisposed == true)
                throw new InvalidOperationException("Item name text belongs to a retired or replaced script owner.");
            input = binding.Input;
            return true;
        }

        public static ScenarioCommandResult Execute(NativeCommandContext command)
        {
            if (command == null) throw new ArgumentNullException(nameof(command));
            if (command.Arguments.Count < 3) return ScenarioCommandResult.Completed((uint)command.Arguments.Count);
            if (!TryGetBoundInputs(command.Runtime, out var input))
            {
                if (command.Runtime.LoverScriptProcess == null && command.Runtime.LoverDateStageContext?.Process == null &&
                    !command.Runtime.ScriptInputClock.HasValue)
                    return ScenarioCommandResult.Completed((uint)command.Arguments.Count);
                throw Unknown("Process/ItemMaster and text interfaces");
            }
            return Execute(command, input);
        }

        public static ScenarioCommandResult Execute(NativeCommandContext command, Inputs input)
        {
            if (command == null) throw new ArgumentNullException(nameof(command));
            var count = command.Arguments.Count;
            if (count < 3) return ScenarioCommandResult.Completed((uint)count);
            if (input == null) throw Unknown("Process/ItemMaster and text interfaces");
            input.Validate?.Invoke();
            if (!Known(input.ProcessPresent, "Process presence") || !Known(input.ItemMasterPresent, "ItemMaster presence"))
                return ScenarioCommandResult.Completed((uint)count);
            var category = unchecked((byte)command.RequireArgument(count - 2));
            if (category >= 7) return ScenarioCommandResult.Completed((uint)count);
            var item = unchecked((int)command.RequireArgument(count - 3));
            //Original checks the complete signedword against48c074 before
            //the eventual SXTH. 65536 must never wrap into item0.
            if (item < 0 || item >= LovePlusItemNameTextMetadata.Capacity(category))
                return ScenarioCommandResult.Completed((uint)count);
            var present = input.CategoryPresent == null ? null : input.CategoryPresent(category);
            if (!Known(present, "category" + category + " metadata owner presence"))
                throw Unknown("safe category metadata input (original NULL child is dereferenced)");
            var girl = 0;
            if (category == 5)
                girl = count >= 4 ? unchecked((short)command.RequireArgument(count - 4)) :
                    unchecked((short)(input.CurrentGirl?.Invoke() ?? throw Unknown("current Process girl")));
            var value = string.Empty;
            if (LovePlusItemNameTextMetadata.TryResolve(category, item, girl, out var textCategory, out var textItem))
            {
                if (Known(input.TextManagerPresent, "TextResource presence"))
                {
                    var read = input.ReadText ?? (input.Catalog == null ? null :
                        new Func<ushort, ushort, string>((cat, id) => input.Catalog.Resolve(cat, id)));
                    if (read == null) throw Unknown("actual TRB reader");
                    value = read(textCategory, textItem) ?? string.Empty;
                    //Original zero-initialized64-byte stack buffer and decoder
                    //reject insufficient capacity, rather than split UTF8.
                    if (Encoding.UTF8.GetByteCount(value) >= 64) value = string.Empty;
                }
            }
            var slot = unchecked((byte)command.RequireLastArgument());
            //48be2c/TRB resolve happens before3e846c's output/slot checks.
            if (slot < LovePlusScriptTextBank.SlotCount && Known(input.OutputPresent, "replacement text interface presence"))
                (input.SetSlot ?? throw Unknown("actual44-slot text consumer"))(slot, value);
            return ScenarioCommandResult.Completed((uint)count);
        }

        private static bool Known(bool? value, string field) => value ?? throw Unknown(field);
        private static NotSupportedException Unknown(string field) => new("Item name text has no observed " + field + ".");
    }
}
