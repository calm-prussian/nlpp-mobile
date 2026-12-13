using System;
using System.IO;
using System.Linq;
using LovePlus.Scenario;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    /// <summary>Explicit QA data injection, never part of natural mail scheduling.</summary>
    public static class LovePlusMailTestSaveBuilder
    {
        public static void RunFromCommandLine()
        {
            var args = Environment.GetCommandLineArgs();
            string Arg(string key) => args[Array.IndexOf(args, key) + 1];
            if (!args.Contains("-mailSeedInput") || !args.Contains("-mailSeedOutput"))
                throw new ArgumentException("Requires explicit -mailSeedInput and -mailSeedOutput paths.");
            var input = Path.GetFullPath(Arg("-mailSeedInput"));
            var output = Path.GetFullPath(Arg("-mailSeedOutput"));
            if (input == output || File.Exists(output))
                throw new IOException("QA seeding must write a new output file, never overwrite the input.");
            var json = File.ReadAllText(input);
            using var reader = new JsonTextReader(new StringReader(json)) { DateParseHandling = DateParseHandling.None };
            var original = JObject.Load(reader);
            var document = LovePlusSaveCodec.Deserialize(json);
            var loaded = LovePlusSaveCodec.Restore(document);
            var box = loaded.Progression.FriendMode.Communications;
            var text = LovePlusFriendMailTextCatalog.LoadFromResources();
            if (box.Mail.Any()) throw new InvalidOperationException("This empty-inbox QA fixture must not replace existing mail.");
            // Fixed *test inputs*, not eligibility rules. These original condition
            // rows offer 3/2/2/0 replies, unlike 446/448 they don't unlock contacts.
            foreach (var girl in new[] { 0, 1, 2 })
            foreach (var id in new[] { 250, 261, 283, 292 })
            {
                if (string.IsNullOrWhiteSpace(text.ResolveIncoming(girl, id)))
                    throw new InvalidOperationException("Missing original incoming text for test sample.");
                var mail = LovePlusGeneratedMailReceiver.TryReceive(loaded.Progression,
                    loaded.ScenarioState, girl, id, loaded.Progression.Calendar.DayPart);
                if (id == 292) box.MarkRead(mail.Id);
            }
            var snapshot = LovePlusSaveCodec.Capture(loaded.Progression, loaded.ScenarioState,
                loaded.Revision, storyMode: loaded.StoryMode).progression.friend_mode;
            var result = (JObject)original.DeepClone();
            result["progression"]["friend_mode"]["mail"] = JArray.FromObject(snapshot.mail);
            result["progression"]["friend_mode"]["incoming_mail_sequence"] = snapshot.incoming_mail_sequence;
            // Exactly two fields change. No receipt effects, contact flags,
            // calendar, personality, RNG, ToDo or story progress are modified.
            var roundTrip = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(result.ToString()));
            if (roundTrip.Progression.FriendMode.Communications.ContactMailFlags !=
                document.progression.friend_mode.contact_mail_flags)
                throw new InvalidOperationException("QA sample unexpectedly unlocked a contact.");
            File.WriteAllText(output, result.ToString() + "\n");
            Debug.Log("LOVEPLUS_MAIL_TEST_SAVE_OK: added=12, replyable=9, output=" + output);
        }
    }
}
