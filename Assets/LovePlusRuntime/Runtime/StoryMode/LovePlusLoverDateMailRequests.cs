using System;
using System.Collections.Generic;
using System.Linq;

namespace LovePlus.Scenario
{
    /// <summary>Normal Mail owner+4110/4120 request bank and +4122 category.
    /// Restore the actual bank before binding; these requests are not inbox mail.
    /// Alternate bank, delivery and non-date producers have separate owners.</summary>
    public sealed class LovePlusLoverDateMailRequests
    {
        [Serializable]
        public sealed class Request
        {
            public byte girl, kind;
            public Request Copy() => new Request { girl = girl, kind = kind };
        }

        [Serializable]
        public sealed class Snapshot
        {
            public byte category;
            public Request[] requests;
        }

        private readonly List<Request> requests;
        private const uint SavedBankKey = 0x4c4d0000;
        public byte Category { get; private set; }
        public int Count => requests.Count;

        public LovePlusLoverDateMailRequests(Snapshot snapshot)
        {
            if (snapshot?.requests == null || snapshot.requests.Length > 4 || snapshot.requests.Any(r => r == null))
                throw new ArgumentException("The current normal mail request bank is required.", nameof(snapshot));
            requests = snapshot.requests.Select(r => r.Copy()).ToList();
            Category = snapshot.category;
        }

        //2791ec constructor, stores279264..279288: bank pointer/count/category
        //are zero for a newly created player. Never use this to upgrade an old save.
        public static void InitializeNewSave(ScenarioGameState game)
        {
            if (game == null) throw new ArgumentNullException(nameof(game));
            for (uint offset = 0; offset < 7; offset++)
                if (game.TryReadNativeValue(SavedBankKey + offset, out _))
                    throw new InvalidOperationException("Normal mail request bank or residual fields already exist.");
            new LovePlusLoverDateMailRequests(new Snapshot
                { category = 0, requests = Array.Empty<Request>() }).StoreInGameState(game);
        }

        public Snapshot CaptureSnapshot() => new Snapshot
        { category = Category, requests = requests.Select(r => r.Copy()).ToArray() };

        //Saved inside the supplied ScenarioGameState transaction. Availability
        //is explicit: older saves never imply an empty original request bank.
        public static LovePlusLoverDateMailRequests FromGameState(ScenarioGameState game)
        {
            if (game == null) throw new ArgumentNullException(nameof(game));
            if (game.ReadNativeValue(SavedBankKey) != 1 || !game.TryReadNativeValue(SavedBankKey + 1, out var count) ||
                !game.TryReadNativeValue(SavedBankKey + 2, out var category)) return null;
            if (count > 4 || category > 255) throw new FormatException("Invalid saved normal mail bank.");
            var restored = new Request[count];
            for (uint i = 0; i < count; i++)
            {
                if (!game.TryReadNativeValue(SavedBankKey + 3 + i, out var pair)) return null;
                if (pair > 65535) throw new FormatException("Invalid saved mail request.");
                restored[i] = new Request { girl = (byte)pair, kind = (byte)(pair >> 8) };
            }
            return new LovePlusLoverDateMailRequests(new Snapshot { category = (byte)category, requests = restored });
        }

        public void StoreInGameState(ScenarioGameState game)
        {
            if (game == null) throw new ArgumentNullException(nameof(game));
            for (uint i = 0; i < 4; i++)
                game.WriteNativeValue(SavedBankKey + 3 + i, i < requests.Count
                    ? (uint)requests[(int)i].girl | (uint)requests[(int)i].kind << 8 : 0);
            game.WriteNativeValue(SavedBankKey + 1, (uint)requests.Count);
            game.WriteNativeValue(SavedBankKey + 2, Category);
            game.WriteNativeValue(SavedBankKey, 1);
        }

        public void Submit(uint kind, uint girl)
        {
            var nativeKind = unchecked((byte)kind);
            var nativeGirl = unchecked((byte)girl);
            if (nativeKind == 0) return;
            if (nativeKind > 102 || nativeKind == 2)
                throw new NotSupportedException("Date mail kind " + nativeKind + " needs its original producer owners.");
            // 0027fe90 writes Category even if 2786b8 retains a higher-priority request.
            if (nativeKind >= 5 && nativeKind <= 9) Category = (byte)(12 - nativeKind);
            else if (nativeKind == 11) Category = 8;
            else if (nativeKind == 12) Category = 9;
            else if (nativeKind == 14) Category = 10;
            else if (nativeKind == 15) Category = 11;
            else if (nativeKind == 17 || nativeKind == 18) Category = 1;
            else if (nativeKind == 19) Category = 2;
            else if (nativeKind == 51 || nativeKind == 54 || nativeKind == 57 || nativeKind == 60) nativeKind = 54;
            if (nativeKind == 9) Enqueue(10, nativeGirl);
            Enqueue(nativeKind, nativeGirl);
        }

        //27fe90 kind17: successful outgoing ordinary-date invitation (when slot1 is inactive).
        public void SubmitOutgoingInvitation(uint girl)
        {
            Category = 1;
            Enqueue(17, unchecked((byte)girl));
        }

        //27fe90 kind18: successful incoming ordinary-date invitation. This
        //queues the original request; its later delivery is a separate owner.
        public void SubmitIncomingInvitation(uint girl)
        {
            Category = 1;
            Enqueue(18, unchecked((byte)girl));
        }

        internal void SubmitMissedAppointment(bool callingActive, byte girl)
        {
            if (!callingActive) Category = 11;
            Enqueue(callingActive ? (byte)16 : (byte)15, girl);
        }

        internal void SubmitHostRequest(byte kind, byte girl)
        {
            if (kind < 5 || kind > 102) throw new ArgumentOutOfRangeException(nameof(kind));
            if (kind == 15 || kind == 16) { SubmitMissedAppointment(kind == 16,girl); return; }
            if (kind <= 14) { Submit(kind,girl); return; }
            Enqueue(kind,girl);
        }

        private void Enqueue(byte kind, byte girl)
        {
            for (var i = 0; kind >= 5 && kind <= 14 && i < requests.Count;)
            {
                var previous = requests[i].kind;
                if (previous < 5 || previous > 14) { i++; continue; }
                //Priority is across girls; equal kinds retain the original girl.
                if (previous >= kind) return;
                requests.RemoveAt(i);
            }
            if (requests.Count == 4) requests.RemoveAt(0);
            requests.Add(new Request { kind = kind, girl = girl });
        }

        public static void Configure(NativeCommandRegistry commands, LovePlusLoverDateMailRequests owner, byte replay,
            ScenarioRuntime runtime = null)
        {
            if (commands == null) throw new ArgumentNullException(nameof(commands));
            commands.Register(157, c =>
            {
                if (runtime != null && !ReferenceEquals(c.Runtime, runtime))
                    throw new InvalidOperationException("Date mail belongs to another VM.");
                var count = (uint)c.Arguments.Count;
                if (count < 2) return ScenarioCommandResult.Completed(count);
                var processReplay = runtime == null ? replay :
                    LovePlusScriptProcessCommands.GetProcess(runtime)?.Replay ?? 0;
                if (processReplay != 0) return ScenarioCommandResult.Completed(count);
                if (owner == null)
                    throw new InvalidOperationException("Date mail requires the current normal mail request bank.");
                owner.Submit(c.RequireArgument(c.Arguments.Count - 2), c.RequireLastArgument());
                return ScenarioCommandResult.Completed(count);
            }, replace: true);
        }

        // 003fa964 -> 0027fe90 for non-date Lover script hosts (Travel, CallingDate,
        // Skip, Outing, LplusHome, HomeInterrupt, OrdinaryEvent, Deferred, Telephone).
        // Mutates and persists directly into Runtime.GameState so staged/live hosts
        // preserve script-submitted requests when they commit.
        public static void ConfigureForGameState(NativeCommandRegistry commands, ScenarioRuntime runtime = null)
        {
            if (commands == null) throw new ArgumentNullException(nameof(commands));
            commands.Register(157, c =>
            {
                if (runtime != null && !ReferenceEquals(c.Runtime, runtime))
                    throw new InvalidOperationException("Date mail belongs to another VM.");
                var count = (uint)c.Arguments.Count;
                if (count < 2) return ScenarioCommandResult.Completed(count);
                var processReplay = LovePlusScriptProcessCommands.GetProcess(c.Runtime)?.Replay ?? 0;
                if (processReplay != 0) return ScenarioCommandResult.Completed(count);
                var gameState = c.Runtime?.GameState;
                if (gameState == null) return ScenarioCommandResult.Completed(count);
                var bank = FromGameState(gameState);
                if (bank == null) return ScenarioCommandResult.Completed(count);
                var kind = unchecked((byte)c.RequireArgument(c.Arguments.Count - 2));
                if (kind == 0 || kind == 2 || kind > 102) return ScenarioCommandResult.Completed(count);
                bank.Submit(kind, c.RequireLastArgument());
                bank.StoreInGameState(gameState);
                return ScenarioCommandResult.Completed(count);
            }, replace: true);
        }
    }
}
