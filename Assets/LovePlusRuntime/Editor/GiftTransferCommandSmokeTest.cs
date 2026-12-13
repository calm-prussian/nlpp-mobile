using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    /// <summary>Original351 transfer outcomes through its actual VM adapter,
    /// plus997's independent read gate and unchanged1000 prefetch contract.</summary>
    public static class GiftTransferCommandSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var proof = JObject.Parse(File.ReadAllText("tools/data/lover_gift_session_native.json"));
            var cases = 0;
            foreach (var row in proof["rows"])
                foreach (var high in new uint[] { 0, 0x10000, 0xabcd0000 })
                    foreach (var extended in new[] { false, true })
                    {
                        var state = new ScenarioGameState();
                        var progression = NewLover((int)row["girl"]);
                        var lover = progression.LoverMode;
                        var item = (uint)row["item"];
                        var history = new LovePlusLoverGiftHistory(state); history.InitializeNewSave();
                        lover.Inventory.RecordPurchase((int)item, 2012, 4, 15);
                        lover.Inventory.SetStatus(item, 5); lover.Appearance.flags_20c = 8;
                        var commands = new NativeCommandRegistry();
                        new LovePlusLoverGiftSession(state, lover, Clock, lover.Inventory).Configure(commands, (byte)row["replay"]);
                        var vm = new ScenarioRuntime(state, commands);
                        var raw = high | item;
                        var consume = (uint)row["consume"];
                        var args = extended ? new uint[] { 17, consume, raw, (uint)row["girl"] } :
                            consume == 0 ? new uint[] { 0, raw, (uint)row["girl"] } : new uint[] { raw, (uint)row["girl"] };
                        Require(LoverDateScriptSmokeTest.Execute(vm, LoverDateScriptSmokeTest.Call(351, args)) == args.Length,
                            "351 lost its original parameter-count result.");
                        Require(lover.Inventory.owned[item] == ((int)row["owned"] != 0) &&
                            lover.Inventory.TryReadSecondaryOwned((int)item, out var given) && given == ((int)row["given"] != 0),
                            "351 high-word/consume/replay changed original ownership.");
                        Require(lover.Appearance.flags_20c == (uint)row["flags"] &&
                            lover.Appearance.gift_clothing_310 == (int)row["clothing"][0] &&
                            lover.Appearance.gift_clothing_variant_312 == (int)row["clothing"][1] &&
                            lover.Appearance.gift_clothing_cooldown_318 == (int)row["cooldown"], "351 changed original appearance effects.");
                        Require(history.TryReadFirstGift(out var first) && first == (int)row["first"] &&
                            history.TryRead(0, out var at) && Hex(at) == (string)row["history"], "351 changed first gift or original FIFO.");
                        Require(state.ReadBitFlag(0x04000123) == (row["bit_flags"].Any() ? 1u : 0u), "351 changed its original unlock bit.");
                        cases++;
                    }
            var untouched = new ScenarioGameState(); var owner = NewLover(0).LoverMode;
            var shortCommands = new NativeCommandRegistry();
            new LovePlusLoverGiftSession(untouched, owner, () => throw new InvalidOperationException("Short arity read clock."), owner.Inventory).Configure(shortCommands);
            var shortVm = new ScenarioRuntime(untouched, shortCommands);
            foreach (var args in new[] { Array.Empty<uint>(), new uint[] { uint.MaxValue } })
                Require(LoverDateScriptSmokeTest.Execute(shortVm, LoverDateScriptSmokeTest.Call(351, args)) == args.Length,
                    "351 short arity failed or accessed business owners.");
            VerifyCount();
            VerifyPresentQuery();
            Debug.Log("LOVEPLUS_GIFT_TRANSFER_COMMAND_OK original-transfer-vm=" + cases + " arity/low16/consume/replay plus997-gates and unchanged1000");
        }

        private static void VerifyCount()
        {
            var inventory = NewLover(0).LoverMode.Inventory;
            var rows = new[] { new[] { 0, 0 }, new[] { 1, 1 }, new[] { 2, 2 }, new[] { 3, 3 },
                new[] { 4, 4 }, new[] { 5, 5 }, new[] { 6, 6 }, new[] { 512, 5 } };
            foreach (var row in rows)
            { inventory.RecordPurchase(row[0], 2012, 4, 15); inventory.SetStatus((uint)row[0], row[1]); }
            //The locked997 opcode87 fixture counts exactly6 for this owned
            //status pattern, independent of0/1/3 ignored script arguments.
            Require(LovePlusLoverGiftSession.CountGiftCandidates(true, 0, true, inventory) == 6,
                "997 counted receipt history or non-eligible ownership/status records.");
            foreach (var replay in new byte[] { 1, 2, 255 })
                Require(LovePlusLoverGiftSession.CountGiftCandidates(true, replay, true, null) == 0,
                    "997 read inventory before its nonzero replay gate.");
            Require(LovePlusLoverGiftSession.CountGiftCandidates(false, 0, true, null) == 0 &&
                LovePlusLoverGiftSession.CountGiftCandidates(true, 0, false, null) == 0,
                "997 manufactured an inventory for a missing owner.");
            var rejected = false;
            try { LovePlusLoverGiftSession.CountGiftCandidates(true, 0, true, null); }
            catch (NotSupportedException) { rejected = true; }
            Require(rejected, "997 treated an unobserved present inventory as empty.");
            Require(!inventory.owned[464], "997 manufactured the selector's fallback gift.");
        }

        private static void VerifyPresentQuery()
        {
            var document = JObject.Parse(File.ReadAllText("tools/data/lover_present_item_query_native.json"));
            foreach (var row in document["rows"])
            {
                var cursor = (uint)row["cursor"];
                var pool = new uint[] { 7, 464, 512, 65535 };
                var value = LovePlusLoverGiftSession.ReadPresentItem((bool)row["process"], (byte)row["replay"],
                    (bool)row["datePresent"], (byte)row["recordEnabled"], row["arguments"].Count(), () =>
                    {
                        var next = (bool)row["poolPresent"] && cursor < 4 ? pool[cursor] : 0;
                        cursor = unchecked(cursor + 1); return next;
                    });
                Require(value == (uint)row["result"] && cursor == (uint)row["cursorAfter"],
                    "1000 changed its original fixed464/prefetch owner/replay/arity/cursor contract.");
            }
        }

        private static LovePlusProgressionState NewLover(int girl)
        {
            var progression = new LovePlusProgressionState();
            progression.LoverMode.CompleteConfession(girl, progression.Relationship((uint)girl),
                new LovePlusOriginalCalendarDate(2012, 4, 9, LovePlusOriginalCalendarDateSeed.Id));
            return progression;
        }
        private static LovePlusLoverDateStageRules.Clock Clock() => new LovePlusLoverDateStageRules.Clock
            { year = 2012, month = 4, day = 15, weekday = 0, hour = 12, minute = 34, second = 56, millisecond = 789 };
        private static string Hex(LovePlusLoverDateStageRules.Clock clock)
        {
            using var stream = new MemoryStream();
            using var writer = new BinaryWriter(stream);
            writer.Write(clock.year); writer.Write(clock.month); writer.Write(clock.day); writer.Write(clock.weekday);
            writer.Write(clock.hour); writer.Write(clock.minute); writer.Write(clock.second); writer.Write(clock.millisecond);
            return BitConverter.ToString(stream.ToArray()).Replace("-", "").ToLowerInvariant();
        }
        private static void Require(bool condition, string message)
        { if (!condition) throw new InvalidOperationException(message); }
    }
}
