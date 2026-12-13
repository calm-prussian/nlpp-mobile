using System;
using System.Collections.Generic;

namespace LovePlus.Scenario
{
    /// <summary>Original Fashion+60/+64/+68, produced by native160/421448.
    /// Transient per Fashion owner, distinct from the currently worn outfit and
    /// the persisted Appearance+322/+324 selected by native1116.</summary>
    public static partial class LovePlusShoppingSwimwear
    {
        public readonly struct Garment : IEquatable<Garment>
        {
            public readonly short Selector;
            public readonly byte Variant;
            public Garment(short selector, byte variant) { Selector = selector; Variant = variant; }
            public bool Equals(Garment other) => Selector == other.Selector && Variant == other.Variant;
        }

        public sealed class Cache
        {
            private readonly Garment[] slots = { new Garment(-1, 0), new Garment(-1, 0), new Garment(-1, 0) };
            // The same original Fashion owns+6f. It survives Actor resets and
            // nested VM calls just like the three+60/+64/+68 garment slots.
            public sbyte LastHairShowStyle { get; internal set; } = -1;
            public Garment Read(uint slot) => slot >= 1 && slot <= 3 ? slots[slot - 1] : new Garment(-1, 0);
            public Garment[] Capture() => (Garment[])slots.Clone();
            internal void Write(int slot, Garment value) => slots[slot] = value;
        }

        private readonly struct Candidate
        {
            public readonly short Selector;
            public readonly byte Variant, Kind;
            public readonly int Unlock, Item;
            public Garment Value => new Garment(Selector, Variant);
            public Candidate(int selector, int variant, int kind, int unlock, int item)
            { Selector = (short)selector; Variant = (byte)variant; Kind = (byte)kind; Unlock = unlock; Item = item; }
        }

        private readonly struct PreviewSeen
        {
            public readonly uint Girl;
            public readonly Garment Value;
            public readonly uint[] Seen;
            public PreviewSeen(uint girl, short selector, byte variant, uint[] seen)
            { Girl = girl; Value = new Garment(selector, variant); Seen = seen; }
        }

        // The visual setter is already shared with native36, but its original
        // 41d3ec tail also marks the actual Appearance clothing seen bank.
        public static void ObservePreview(uint girl, Garment garment, LovePlusLoverAppearanceState appearance)
        {
            if (appearance == null || garment.Selector == -1) return;
            if (appearance.clothing_seen_298?.Length != 4)
                throw new NotSupportedException("Original shopping clothing seen bank is unknown.");
            foreach (var effect in PreviewEffects)
                if (effect.Girl == girl && effect.Value.Equals(garment))
                {
                    for (var i = 0; i < 4; i++) appearance.clothing_seen_298[i] |= effect.Seen[i];
                    return;
                }
            throw new NotSupportedException("The original shopping preview setter is unavailable for this candidate.");
        }

        public static void Generate(uint girl, byte kind, Cache cache, LovePlusLoverAppearanceState appearance,
            Func<int, bool> ownsSecondary, Func<uint, uint> random)
        {
            if (girl >= 3 || cache == null || random == null) throw new ArgumentException("Invalid shopping Fashion owner.");
            var preferred = new List<Garment>(30);
            var all = new List<Garment>(30);
            foreach (var candidate in Special[girl])
            {
                if (candidate.Kind != kind) continue;
                if (all.Count < 30) all.Add(candidate.Value);
                if (appearance != null)
                {
                    if (appearance.clothing_unlock_2bc?.Length != 2)
                        throw new NotSupportedException("Original shopping clothing unlock bank is unknown.");
                    if ((appearance.clothing_unlock_2bc[candidate.Unlock / 32] & (1u << (candidate.Unlock % 32))) != 0) continue;
                }
                preferred.Add(candidate.Value);
                if (preferred.Count == 30) break;
            }
            // The original considers inventory-backed clothes only when the
            // preceding special-unlock stage has fewer than three preferreds.
            if (preferred.Count < 3)
                foreach (var candidate in Items[girl])
                {
                    if (candidate.Kind != kind) continue;
                    if (all.Count < 30) all.Add(candidate.Value);
                    if (ownsSecondary?.Invoke(candidate.Item) == true) continue;
                    preferred.Add(candidate.Value);
                    if (preferred.Count == 30) break;
                }
            if (preferred.Count < 3)
            {
                foreach (var candidate in Fallback[girl])
                {
                    if (candidate.Kind != kind || all.Contains(candidate.Value) || all.Count >= 30) continue;
                    all.Add(candidate.Value);
                }
                preferred = all;
            }
            if (preferred.Count < 3) return; // Keep the original three caches.
            for (var slot = 0; slot < 3;)
            {
                var draw = random((uint)preferred.Count);
                if (draw >= preferred.Count) throw new InvalidOperationException("Shopping random draw exceeded the original bound.");
                var selected = preferred[(int)draw];
                // Original checks all three current slots, including not-yet
                // overwritten old candidates. Retries consume actual game RNG.
                if (cache.Read(1).Equals(selected) || cache.Read(2).Equals(selected) || cache.Read(3).Equals(selected)) continue;
                cache.Write(slot++, selected);
            }
        }

        public static void Keep(Cache cache, uint slot, LovePlusLoverAppearanceState appearance)
        {
            if (slot < 1 || slot > 3 || appearance == null) return;
            var selected = cache.Read(slot);
            appearance.special_clothing_322 = selected.Selector;
            appearance.special_clothing_variant_324 = selected.Variant;
        }

        public static void Buy(uint girl, Cache cache, uint slot, LovePlusLoverAppearanceState appearance,
            Func<int, bool> ownsSecondary)
        {
            if (slot < 1 || slot > 3) return;
            var selected = cache.Read(slot);
            if (appearance != null)
            {
                appearance.gift_clothing_secondary_314 = selected.Selector;
                appearance.gift_clothing_secondary_variant_316 = selected.Variant;
                appearance.gift_clothing_secondary_cooldown_319 = 30;
                appearance.flags_20c &= ~16u;
            }
            foreach (var candidate in Special[girl])
                if (candidate.Value.Equals(selected))
                {
                    if (appearance != null)
                    {
                        if (appearance.clothing_unlock_2bc?.Length != 2)
                            throw new NotSupportedException("Original shopping clothing unlock bank is unknown.");
                        appearance.clothing_unlock_2bc[candidate.Unlock / 32] |= 1u << (candidate.Unlock % 32);
                    }
                    return;
                }
            // Retail72e4e4 falls into72e4f0: this is an ownership query, not
            // an acquisition or wallet operation. Do not invent a purchase.
            foreach (var bank in new[] { Items[girl], Fallback[girl] })
                foreach (var candidate in bank)
                    if (candidate.Value.Equals(selected))
                    {
                        if (candidate.Item >= 0 && candidate.Item <= 512) ownsSecondary?.Invoke(candidate.Item);
                        return;
                    }
        }
    }

    /// <summary>One actual ScriptProcess binding for160..164 and1116.</summary>
    public sealed class LovePlusShoppingSwimwearCommands : IDisposable
    {
        public static void ConfigureAbsent(NativeCommandRegistry commands)
        {
            foreach (var id in new uint[] { 160, 161, 162, 163, 164, 1116 })
                commands.Register(id, context =>
                {
                    var process = context.Runtime.LoverScriptProcess ?? context.Runtime.LoverDateStageContext?.Process;
                    var arity = (uint)context.Arguments.Count;
                    if (id == 164)
                        return ScenarioCommandResult.Completed(arity == 0 || process == null ? 0 :
                            context.Runtime.UniqueRandom.Next(unchecked((byte)context.RequireLastArgument())));
                    if (process == null || id != 163 && arity < 2 || id == 1116 && process.Replay == 1)
                        return ScenarioCommandResult.Completed(arity);
                    if (id == 163)
                    {
                        context.Runtime.UniqueRandom.Clear();
                        var seed = context.Runtime.UniqueRandomSeed ??
                            throw new NotSupportedException("Shopping unique random needs its actual Profile birthday and Process clock.");
                        var count = arity == 0 ? (byte)0 : unchecked((byte)context.RequireLastArgument());
                        context.Runtime.UniqueRandom.Initialize(count == 0 ? (byte)9 : count, seed());
                        return ScenarioCommandResult.Completed(arity);
                    }
                    throw new NotSupportedException("Shopping swimwear requires its actual per-girl Fashion candidates and appearance owner.");
                }, replace: true);
        }

        public sealed class Owner
        {
            public LovePlusShoppingSwimwear.Cache Cache;
            public Func<LovePlusLoverAppearanceState> AcquireAppearance;
            // Null means the native inventory owner is absent. Present legacy
            // owners with unknown records must throw, never assume unowned.
            public Func<int, bool> OwnsSecondary;
            public Action<LovePlusShoppingSwimwear.Garment> Preview;
        }
        private readonly ScenarioRuntime runtime;
        private readonly Func<bool> current;
        private readonly Func<uint, Owner> owner;
        private readonly byte replay;
        private bool disposed;

        public LovePlusShoppingSwimwearCommands(NativeCommandRegistry commands, ScenarioRuntime runtime,
            byte replay, Func<uint, Owner> owner, Func<bool> current)
        {
            if (commands == null) throw new ArgumentNullException(nameof(commands));
            this.runtime = runtime ?? throw new ArgumentNullException(nameof(runtime));
            this.owner = owner ?? throw new ArgumentNullException(nameof(owner));
            this.current = current ?? throw new ArgumentNullException(nameof(current));
            this.replay = replay;
            foreach (var native in new uint[] { 160, 161, 162, 163, 164, 1116 })
                commands.Register(native, c => Execute(c, native), replace: true);
        }

        private ScenarioCommandResult Execute(NativeCommandContext context, uint native)
        {
            if (disposed || !ReferenceEquals(context.Runtime, runtime) || !current())
                throw new InvalidOperationException("Shopping swimwear command belongs to a retired ScriptProcess.");
            var arity = (uint)context.Arguments.Count;
            if (native == 163)
            {
                runtime.UniqueRandom.Clear();
                var seed = runtime.UniqueRandomSeed ?? throw new NotSupportedException("Shopping unique random needs its actual Profile birthday and Process clock.");
                var count = arity == 0 ? (byte)0 : unchecked((byte)context.RequireLastArgument());
                runtime.UniqueRandom.Initialize(count == 0 ? (byte)9 : count, seed());
                return ScenarioCommandResult.Completed(arity);
            }
            if (native == 164) return ScenarioCommandResult.Completed(arity == 0 ? 0 :
                runtime.UniqueRandom.Next(unchecked((byte)context.RequireLastArgument())));
            if (arity < 2 || native == 1116 && replay == 1) return ScenarioCommandResult.Completed(arity);
            var girl = context.RequireLastArgument();
            var slot = context.RequireArgument(context.Arguments.Count - 2);
            var target = girl >= 3 ? null : owner(girl);
            if (native == 1116)
            {
                // 420404 returns for an absent per-girl Fashion child.
                if (target != null && slot >= 1 && slot <= 3)
                    LovePlusShoppingSwimwear.Keep(target.Cache, slot, target.AcquireAppearance?.Invoke());
            }
            else
            {
                if (target == null) throw new NotSupportedException("Shopping command has no actual requested girl's Fashion owner.");
                if (native == 160)
                    LovePlusShoppingSwimwear.Generate(girl, unchecked((byte)slot), target.Cache,
                        target.AcquireAppearance?.Invoke(), target.OwnsSecondary, runtime.GameState.NextRandom);
                else if (native == 161 && slot >= 1 && slot <= 3)
                {
                    var garment = target.Cache.Read(slot);
                    LovePlusShoppingSwimwear.ObservePreview(girl, garment, target.AcquireAppearance?.Invoke());
                    (target.Preview ?? throw new NotSupportedException("Shopping try-on presenter is unavailable."))(garment);
                }
                else if (native == 162)
                {
                    if (slot >= 1 && slot <= 3)
                        LovePlusShoppingSwimwear.Buy(girl, target.Cache, slot, target.AcquireAppearance?.Invoke(), target.OwnsSecondary);
                    runtime.UniqueRandom.Clear();
                }
            }
            return ScenarioCommandResult.Completed(arity);
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            runtime.UniqueRandom.Clear();
        }
    }
}
