using System;
using System.Collections.Generic;
using System.Linq;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusLoverFoodManagerState
    {
        private Action<IReadOnlyList<uint>> setRecipeLabels;
        private ScenarioRuntime recipeRuntime;
        private long recipeBindingGeneration;
        internal bool HasRecipeTextConsumer => setRecipeLabels != null;
        public IReadOnlyList<uint> RecipeMenu
        {
            get { CheckAlive(); return recipeMenuBank.ReadMenu(this); }
        }
        public bool HasGeneratedRecipeMenu => !disposed && recipeMenuBank.HasGeneratedMenu;

        //440aec uses a 255-character buffer and TRB category0x6300, index=recipe.
        //Original writes text slots24 onwards.
        public void BindRecipeMenuText(Action<IReadOnlyList<uint>> writeLabels)
        { CheckAlive(); setRecipeLabels = writeLabels ?? throw new ArgumentNullException(nameof(writeLabels)); }

        public void BindRecipeMenuTextSlots(Action<int, string> setSlot, LovePlusFriendMailTextCatalog catalog = null)
        {
            CheckAlive();
            if (setSlot == null) { setRecipeLabels = null; return; }
            BindRecipeMenuText(recipes =>
            {
                var text = catalog ?? LovePlusFriendMailTextCatalog.LoadFromResources();
                for (var i = 0; i < recipes.Count; i++)
                    setSlot(24 + i, text.Resolve(0x6300, checked((int)recipes[i])));
            });
        }

        public static uint[] CollectRecipeMenu(ScenarioGameState state)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            return CollectRecipeMenu(state, state);
        }

        //Process+78 supplies the Bit owner, while8a8348 supplies the shared
        //random stream.726138 dereferences a NULL Bit owner; that unsupported
        //input must not manufacture the two fallback learned recipes.
        public static uint[] CollectRecipeMenu(ScenarioGameState bitOwner, ScenarioGameState randomOwner)
        {
            if (bitOwner == null)
                throw new NotSupportedException("Original recipe collection requires its Bit owner (NULL is unsafe).");
            if (randomOwner == null) throw new ArgumentNullException(nameof(randomOwner));
            var items = new List<uint>();
            for (var recipe = 1u; recipe <= 106; recipe++)
                if (bitOwner.ReadBitFlag(0x0400004e + recipe) != 0) items.Add(recipe);
            if (items.Count < 2) { items.Clear(); items.Add(1); items.Add(23); }
            // Original full-array swap on every item, then cap to five.
            for (var i = 0; i < items.Count; i++)
            {
                var other = (int)randomOwner.NextRandom((uint)items.Count);
                var value = items[i]; items[i] = items[other]; items[other] = value;
            }
            return items.Take(5).ToArray();
        }

        public uint ReadRecipeMenu(uint index)
        { var menu = RecipeMenu; return index < menu.Count ? menu[(int)index] : 1u; }

        internal void SetRecipeMenuSelector(uint selector)
        { CheckAlive(); recipeMenuBank.WriteSelector(this, selector); }

        internal void ValidateRecipeMenuRequest(bool textManagerPresent)
        {
            CheckAlive();
            if (textManagerPresent && setRecipeLabels == null)
                throw new NotSupportedException("Original recipe menu requires its actual dynamic text slot consumer.");
        }

        internal uint GenerateRecipeMenu(ScenarioGameState bitOwner, ScenarioGameState randomOwner,
            bool textManagerPresent)
        {
            ValidateRecipeMenuRequest(textManagerPresent);
            if (textManagerPresent && bitOwner == null)
                throw new NotSupportedException("Original recipe collection requires its Bit owner (NULL is unsafe).");
            if (textManagerPresent && randomOwner == null)
                throw new ArgumentNullException(nameof(randomOwner));
            MarkProcessPending(0x4ec036ab);
            uint count = 0;
            //25eb78 tests the actual TextManager before reading Bit/shuffling
            //or modifying the retained global menu. NULL still publishes0.
            if (textManagerPresent)
            {
                var menu = CollectRecipeMenu(bitOwner, randomOwner);
                recipeMenuBank.PublishMenu(this, menu);
                setRecipeLabels(RecipeMenu);
                count = (uint)menu.Length;
            }
            PublishProcessValue(0x4ec036ab, count);
            return processKvs?.Read(0x4ec036ab) ?? 0;
        }

        internal uint SelectRecipeMenu(uint index)
        {
            //An unobserved retained bank is unsupported, not a known empty
            //menu. Reject it before dirtying this process's previous result.
            var selected = ReadRecipeMenu(index);
            MarkProcessPending(0xb13d7c9b);
            PublishProcessValue(0xb13d7c9b, selected);
            return processKvs?.Read(0xb13d7c9b) ?? 0;
        }

        private void ValidateRecipeConfiguration(ScenarioRuntime runtime)
        {
            CheckAlive();
            if (runtime != null && runtime.Status != ScenarioRuntimeStatus.Idle ||
                recipeRuntime != null && !ReferenceEquals(recipeRuntime, runtime) &&
                recipeRuntime.Status != ScenarioRuntimeStatus.Idle && recipeRuntime.Status != ScenarioRuntimeStatus.Completed &&
                recipeRuntime.Status != ScenarioRuntimeStatus.Faulted)
                throw new InvalidOperationException("A pending recipe VM must end before rebinding its FoodDrawProcess.");
        }

        private void ConfigureRecipeMenu(NativeCommandRegistry commands, ScenarioRuntime runtime)
        {
            ValidateRecipeConfiguration(runtime);
            recipeRuntime = runtime;
            var generation = ++recipeBindingGeneration;
            void Validate(NativeCommandContext context)
            {
                CheckAlive();
                if (generation != recipeBindingGeneration || runtime != null && !ReferenceEquals(context.Runtime, runtime))
                    throw new InvalidOperationException("Recipe command belongs to a retired or foreign scene VM.");
            }
            commands.Register(566, c =>
            {
                Validate(c);
                if (c.Arguments.Count == 1) recipeMenuBank.WriteSelector(this, c.RequireLastArgument());
                return ScenarioCommandResult.Completed((uint)c.Arguments.Count);
            }, replace: true);
            commands.Register(567, c =>
            {
                Validate(c);
                return ScenarioCommandResult.Completed(GenerateRecipeMenu(c.GameState, c.GameState,
                    textManagerPresent: true));
            }, replace: true);
            commands.Register(568, c =>
            {
                Validate(c);
                if (c.Arguments.Count != 1) return ScenarioCommandResult.Completed((uint)c.Arguments.Count);
                return ScenarioCommandResult.Completed(SelectRecipeMenu(c.RequireLastArgument()));
            }, replace: true);
        }
    }
}
