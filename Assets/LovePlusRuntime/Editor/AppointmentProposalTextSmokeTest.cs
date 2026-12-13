using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class AppointmentProposalTextSmokeTest
    {
        public static void RunFromCommandLine() => Debug.Log(RunChecks());
        public static string RunChecks()
        {
            var proof = JObject.Parse(File.ReadAllText("tools/data/appointment_proposal_text_native.json"));
            var bytes = File.ReadAllBytes("extracted/partition0/romfs/SystemData/TextResource/textresource_jpn.trb");
            using var hash = SHA256.Create();
            if (BitConverter.ToString(hash.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant() != (string)proof["trb_sha256"])
                throw new InvalidOperationException("Proposal text proof belongs to another original TRB.");
            var text = LovePlusFriendMailTextCatalog.Parse(bytes);
            var bank = new LovePlusScriptTextBank();
            var resolver = new LovePlusDialogueTextResolver(LovePlusDialogueProfile.CreateDemo());
            using var scope = new LovePlusLoverDateTextScope(resolver, text, bank);
            var order = new List<int>();
            var changed = typeof(LovePlusScriptTextBank).GetEvent("Changed", BindingFlags.Instance | BindingFlags.NonPublic);
            Action<int> onChanged = slot => order.Add(slot);
            changed.GetAddMethod(true).Invoke(bank, new object[] { onChanged });
            bank.Write(24, "existing-ticket"); bank.Write(43, "retained-tail");
            var checks = 0;
            foreach (var row in proof["rows"])
            {
                var observed = new bool[44]; var previous = new string[44];
                for (var slot = 0; slot < 44; slot++) observed[slot] = bank.TryRead(slot, out previous[slot]);
                order.Clear(); scope.SetAppointmentProposal((int)row["map"]);
                Need(order.SequenceEqual(new[] { 18, 19 }), "Proposal slots were published out of original order."); checks++;
                Need(bank.TryRead(18, out var noun) && noun == (string)row["slot18"] &&
                    noun == text.Resolve(0x303, (int)row["lookups"][0][1]),
                    "Proposal noun used the ticket formatter instead of original303/1 or15."); checks++;
                Need(bank.TryRead(19, out var map) && map == (string)row["slot19"] &&
                    resolver.Resolve(text.Resolve(0x200, 19), false).Text == map,
                    "Proposal place did not use the actual original35c2c8 map label."); checks++;
                for (var slot = 0; slot < 44; slot++)
                {
                    if (slot is 18 or 19) continue;
                    Need(bank.TryRead(slot, out var value) == observed[slot] && value == previous[slot],
                        "Proposal text changed a slot outside18/19, including the existing ticket.");
                }
                checks++;
            }
            scope.Dispose();
            var rejected = false;
            try { scope.SetAppointmentProposal(205); }
            catch (ObjectDisposedException) { rejected = true; }
            Need(rejected && bank.TryRead(24, out var retained) && retained == "existing-ticket", "Disposed proposal text still wrote to the shared bank."); checks++;
            changed.GetRemoveMethod(true).Invoke(bank, new object[] { onChanged });
            bank.Dispose();
            return "LOVEPLUS_APPOINTMENT_PROPOSAL_TEXT_OK checks=" + checks + " original12fragments/TRB303-1-15/18-before19/ticket-retained";
        }
        private static void Need(bool value, string message)
        { if (!value) throw new InvalidOperationException(message); }
    }
}
