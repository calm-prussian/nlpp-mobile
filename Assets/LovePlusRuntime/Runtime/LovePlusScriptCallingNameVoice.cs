using System;

namespace LovePlus.Scenario
{
    /// <summary>One actual ScriptProcess's Profile/NameCode reader and +278.
    /// The friend flag, Profile+34 and Player existence are explicit owners;
    /// the entry heroine is not a replacement for any of them.</summary>
    public sealed class LovePlusScriptCallingNameVoice : IDisposable
    {
        private readonly ScenarioRuntime runtime;
        private readonly LovePlusPlayerProfile profile;
        private readonly uint? profileGirl;
        private readonly bool forceKind, playerPresent;
        private readonly byte? replay;
        private readonly LovePlusFriendMailTextCatalog text;
        private readonly Action<int, string> setText;
        private readonly Func<bool> current;
        public ScenarioGameState NameState { get; }
        private bool disposed;
        public uint ProcessKind { get; private set; }

        public LovePlusScriptCallingNameVoice(ScenarioRuntime runtime, LovePlusPlayerProfile profile,
            uint? profileGirl, bool forceKind, byte? replay, LovePlusFriendMailTextCatalog text,
            Action<int, string> setText, Func<bool> current = null, bool playerPresent = true,
            ScenarioGameState nameState = null)
        {
            this.runtime = runtime ?? throw new ArgumentNullException(nameof(runtime));
            this.profile = profile; //104 never reads Profile; voice readers provide the actual owner.
            this.profileGirl = profileGirl; this.forceKind = forceKind; this.replay = replay;
            this.text = text; this.setText = setText; this.current = current;
            this.playerPresent = playerPresent;
            NameState = nameState ?? runtime.GameState;
            if (runtime.CallingNameVoice != null) throw new InvalidOperationException("The Process already owns a name reader.");
            runtime.CallingNameVoice = this;
        }

        private void RequireActive()
        {
            if (disposed || !ReferenceEquals(runtime.CallingNameVoice, this) || current?.Invoke() == false)
                throw new InvalidOperationException("Name voice belongs to a retired ScriptProcess.");
        }

        public uint? Resolve(uint selector)
        {
            RequireActive();
            return ResolveCurrent(selector, NameState, profile, profileGirl, text, setText,
                forceKind ? ProcessKind : (uint?)null, playerPresent);
        }

        // Used for read-only clip preparation too: no text callback means no
        // TRB writes. Actual playback resolves again through its live owner.
        public static uint? ResolveCurrent(uint selector, ScenarioGameState state, LovePlusPlayerProfile profile,
            uint? profileGirl, LovePlusFriendMailTextCatalog text = null, Action<int, string> setText = null,
            uint? forcedKind = null, bool playerPresent = true) => LovePlusNativeNameVoice.Resolve(selector, girl =>
            {
                uint kind;
                if (forcedKind.HasValue) kind = forcedKind.Value;
                else
                {
                    if (!profileGirl.HasValue) throw new NotSupportedException("Original Profile calling-name girl is unknown.");
                    kind = 0;
                    if (playerPresent && profileGirl.Value == (uint)girl &&
                        !LovePlusLoverPlayerNameSession.TryReadEffectiveKind(state, out kind))
                        throw new NotSupportedException("Original NameCode current kind is unknown.");
                }
                if (!playerPresent) return 0xb77;
                if (kind > 4 || !LovePlusLoverPlayerNameSession.TryReadPronunciation(state, (int)kind, out var code))
                    throw new NotSupportedException("Original calling-name pronunciation is unknown.");
                if (text != null && setText != null)
                {
                    if (profile == null) throw new NotSupportedException("Original calling-name Profile is unknown.");
                    setText(4, text.ResolvePlayerCallingName(profile.FamilyName, profile.GivenName,
                        profile.FamilyNameReading, profile.GivenNameReading, girl, (int)kind, code));
                }
                return code;
            }, null);

        // 3f55cc/104 ->3e9470: replay1 rejects, argc1 defaults update=true,
        // only unsigned kind<=4. The actual Player write is independent of
        // whether this request updates the Process's forced-name kind.
        public ScenarioCommandResult SetKind(NativeCommandContext command)
        {
            RequireActive();
            if (!ReferenceEquals(command.Runtime, runtime)) throw new InvalidOperationException("Name command belongs to another VM.");
            var argc = command.Arguments.Count;
            //Replay is only needed by a nonempty write command. A scene can
            //play its dialogue before this optional native field is observed.
            if (argc != 0 && !replay.HasValue)
                throw new NotSupportedException("Calling-name Process replay mode is unknown.");
            if (argc != 0 && replay != 1)
            {
                var kind = command.RequireLastArgument();
                if (kind <= 4)
                {
                    if (playerPresent) LovePlusLoverPlayerNameSession.SetNativeCurrentKind(NameState, kind);
                    if (argc == 1 || command.RequireArgument(argc - 2) != 0) ProcessKind = kind;
                }
            }
            return ScenarioCommandResult.Completed((uint)argc);
        }

        internal static ScenarioCommandResult ExecuteSetKind(NativeCommandContext command)
        {
            var argc = command.Arguments.Count;
            if (argc == 0 || command.RequireLastArgument() > 4)
                return ScenarioCommandResult.Completed((uint)argc);
            if (command.Runtime.CallingNameVoice is { } owner)
                return owner.SetKind(command);
            var process = LovePlusScriptProcessCommands.GetProcess(command.Runtime);
            if (process == null || process.Replay == 1)
                return ScenarioCommandResult.Completed((uint)argc);
            throw new NotSupportedException("Native104 requires its actual ScriptProcess NameCode owner.");
        }

        internal static ScenarioCommandResult ExecuteGetKind(NativeCommandContext command)
        {
            if (command.Runtime.CallingNameVoice is { } owner)
                return ScenarioCommandResult.Completed(owner.ReadKind());
            return ScenarioCommandResult.Completed(
                LovePlusReviewedStateQueryCommands.TryGetInputs(command.Runtime, out var input) && input.PlayerPresent
                    ? ReadPlayerKind(command.GameState) : 0u);
        }

        internal uint ReadKind()
        {
            RequireActive();
            return playerPresent ? ReadPlayerKind(NameState) : 0u;
        }

        internal static uint ReadPlayerKind(ScenarioGameState state)
        {
            if (!LovePlusLoverPlayerNameSession.TryReadEffectiveKind(state, out var kind))
                throw new NotSupportedException("The actual NameCodeRecord override/kind fields are unavailable.");
            return kind;
        }

        internal void ResetProcess() { RequireActive(); ProcessKind = 0; }
        public void Dispose()
        {
            disposed = true;
            if (ReferenceEquals(runtime.CallingNameVoice, this)) runtime.CallingNameVoice = null;
        }
    }
}
