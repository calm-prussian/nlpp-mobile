using System;

namespace LovePlus.Scenario
{
    //One manager.slot6 C1. This is independent of the VM, text bank, Player,
    //and DatePlay's separate studio. CallingDate borrows this same Home owner.
    public sealed class LovePlusHomeStudioPresentationOwner : IDisposable
    {
        private ScenarioRuntime binding;
        private int bindingGeneration;
        private LovePlusOrdinaryScenePresentationState state = new LovePlusOrdinaryScenePresentationState();
        public bool IsRetired => state == null;
        //Home+d4 is a separate Fashion manager, retained with this same Home
        //root across controller changes. This token identifies its transient
        //caches; it is neither a Player save field nor the C1 studio itself.
        public object FashionManagerOwner { get; } = new object();
        public LovePlusOrdinaryScenePresentationState State => state ??
            throw new ObjectDisposedException(nameof(LovePlusHomeStudioPresentationOwner));

        public void BindBackup(NativeCommandRegistry commands, ScenarioRuntime runtime,
            Action<uint, uint> restoreCamera, Action<uint> restoreMotion,
            Action validate = null, LovePlusOrdinaryDialogueCache dialogueCache = null,
            IScenarioPresentationSink presentation = null, IScenarioSecondaryBackgroundSink background = null)
        {
            if (runtime == null || IsRetired) throw new InvalidOperationException("Home studio has retired.");
            binding = runtime;
            var generation = ++bindingGeneration;
            LovePlusOrdinarySceneCommands.BindBackup(commands, State, restoreCamera, restoreMotion,
                dialogueCache, presentation, validate: context =>
                {
                    if (IsRetired || generation != bindingGeneration || !ReferenceEquals(binding, runtime) ||
                        !ReferenceEquals(context.Runtime, runtime))
                        throw new InvalidOperationException("Home studio command belongs to a retired VM or C1 generation.");
                    validate?.Invoke();
                }, background: background);
        }

        public void Release(ScenarioRuntime runtime)
        {
            if (!ReferenceEquals(binding, runtime)) return;
            binding = null;
            bindingGeneration++;
        }

        public void Dispose()
        {
            binding = null;
            bindingGeneration++;
            state = null;
        }
    }
}
