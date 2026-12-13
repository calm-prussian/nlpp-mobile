using System;
using System.Collections.Generic;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusLoverFoodManagerState
    {
        private readonly float[] foodsetPosition = new float[3], foodsetRotation = new float[3];
        public IReadOnlyList<float> FoodsetPosition => Array.AsReadOnly(foodsetPosition);
        public IReadOnlyList<float> FoodsetRotation => Array.AsReadOnly(foodsetRotation);
        public bool FoodsetLinked { get; private set; }
        public uint FoodsetBone { get; private set; }
        public bool FoodsetPresentationReady { get; private set; }
        public bool FoodsetVisible { get; private set; } = true;
        public bool IsLunchBox { get; private set; }
        //The descriptor (*child) survives before its aggregate renderer+8 is
        //created. A zero-dish descriptor still has writable whole-food TRS.
        public bool FoodsetDescriptorPresent { get; private set; }
        public bool FoodsetModelPresent { get; private set; }
        //FoodDraw+9e0 survives model teardown;1080(nonzero) never overwrites it.
        public float? ObservedTableOffsetY => recipeMenuBank.ReadObservedTableOffset(this);
        public float TableOffsetY => ObservedTableOffsetY ?? throw new NotSupportedException(
            "This shared FoodDraw table offset is unknown; observe its actual character/Scene83 producer first.");
        public event Action TransformsChanged;

        public void ReceiveTableOffsetGirl(uint displayedGirl)
        {
            CheckAlive();
            var value = LovePlusFoodTableOffsetCommands.OriginalTableOffset(displayedGirl);
            recipeMenuBank.WriteTableOffset(this, value);
            SetFoodsetTableY(value);
        }
        public void SetFoodsetTableY(float y)
        {
            CheckAlive();
            if (!FoodsetDescriptorPresent) return;
            foodsetPosition[1] = y;
            Array.Clear(foodsetRotation, 0, 3);
            //The presenter always applies original unity scale on this root.
            TransformsChanged?.Invoke();
        }

        //The public dispatcher also uses this before dirtying a retained KVS
        //word. Direct component callers receive the same preflight guarantee.
        internal void ValidateLunchBoxRequest()
        {
            CheckAlive();
            if (State == 4 && PendingTicket != null && !ReferenceEquals(PendingTicket, temporaryTicket))
                throw new InvalidOperationException("The food resource request is still pending.");
            //564 preserves the complete girl's word. Unsupported model table
            //indices must fail before replacing a live temporary/descriptor.
            if (State == 4 && girl > 2)
                throw new NotSupportedException("Original obento model girl is outside the restored resource domain.");
        }

        public void BeginLunchBox(uint packed, uint effect = 1)
        {
            ValidateLunchBoxRequest();
            MarkProcessPending(FoodsetHash);
            if (State != 4) { messages[0x5fb9cab4] = 0x2e; return; }
            PendingTicket = new ScenarioAsyncTicket(ScenarioTicketKind.Platform, label: "lover-lunchbox");
            ReleaseTemporaryFood();
            ResetFoodsetTransform();
            IsLunchBox = true;
            Foodset = packed; Effect = effect;
            Dishes = LovePlusLoverFoodManagerData.CreateLunchBox(packed, girl);
            State = 6;
            showFoodset(this);
        }

        private void ResetFoodsetTransform()
        {
            Array.Clear(foodsetPosition, 0, 3); Array.Clear(foodsetRotation, 0, 3);
            FoodsetDescriptorPresent = true;
            FoodsetModelPresent = false;
            FoodsetPresentationReady = false; FoodsetVisible = true;
            IsLunchBox = false; //267428/26745c preserve the owner's link byte and bone token.
        }

        //25e738 state8 clears child+a0 after creating the new transform graph,
        //before state9 publishes its completion word. Do not notify the old
        //follower between that reset and the new-model observation below.
        public bool PrepareFoodsetPresentationCompletion(ScenarioAsyncTicket ticket)
        {
            if (!Matches(ticket) || !FoodsetDescriptorPresent || State != 6) return false;
            CheckAlive();
            FoodsetLinked = false; //26779c(0) preserves the full bone token+a4.
            return true;
        }

        //Called only by the real aggregate-model producer. The original625
        //can change model+8c before the later KVS/resource-ready publication.
        //A retired or replaced request cannot publish another model owner.
        public bool ObserveFoodsetModelCreated(ScenarioAsyncTicket ticket)
        {
            if (!Matches(ticket) || !FoodsetDescriptorPresent || State != 6) return false;
            CheckAlive();
            if (FoodsetModelPresent) return true;
            FoodsetModelPresent = true;
            TransformsChanged?.Invoke();
            return true;
        }

        private void ResetFoodsetPresence()
        {
            FoodsetDescriptorPresent = false;
            FoodsetModelPresent = false;
            FoodsetPresentationReady = false;
        }

        public void SetFoodsetVisible(bool visible)
        {
            CheckAlive();
            if (!FoodsetModelPresent) return;
            FoodsetVisible = visible;
            TransformsChanged?.Invoke();
        }

        public void LinkFoodset(uint bone)
        {
            CheckAlive();
            FoodsetLinked = bone != 0;
            if (bone != 0) FoodsetBone = bone;
            TransformsChanged?.Invoke();
        }

        public void SetFoodsetTransform(float x, float y, float z, float rx, float ry, float rz)
        {
            CheckAlive();
            if (!FoodsetDescriptorPresent) return;
            foodsetPosition[0] = x; foodsetPosition[1] = y; foodsetPosition[2] = z;
            const float degreesToRadians = 0.01745329238474369f;
            foodsetRotation[0] = rx * degreesToRadians; foodsetRotation[1] = ry * degreesToRadians;
            foodsetRotation[2] = rz * degreesToRadians;
            TransformsChanged?.Invoke();
        }

        public void SetDishTransform(uint index, bool rotation, float x, float y, float z)
        {
            CheckAlive();
            var dish = VisibleDish(index);
            if (dish == null) return;
            var values = new[] { x, y, z };
            if (rotation)
            {
                for (var i = 0; i < values.Length; i++) values[i] *= 0.01745329238474369f;
                dish.Rotation = Array.AsReadOnly(values);
            }
            else dish.Position = Array.AsReadOnly(values);
            TransformsChanged?.Invoke();
        }

        private void ConfigureFoodTransforms(NativeCommandRegistry commands)
        {
            //3fccec reads the VM stack top first. FoodDraw receives
            //fb78da0c/0d/0e as X/Y/Z and resets rotation and scale.
            commands.Register(582, c =>
            {
                if (c.Arguments.Count == 3)
                    SetFoodsetTransform(c.RequireLastArgument(), c.RequireArgument(1), c.RequireArgument(0), 0, 0, 0);
                return ScenarioCommandResult.Completed((uint)c.Arguments.Count);
            }, replace: true);
            commands.Register(625, c =>
            {
                if (c.Arguments.Count == 1) SetFoodsetVisible(c.RequireLastArgument() != 0);
                return ScenarioCommandResult.Completed((uint)c.Arguments.Count);
            }, replace: true);
            commands.Register(697, c =>
            {
                if (c.Arguments.Count == 1) LinkFoodset(c.RequireLastArgument());
                return ScenarioCommandResult.Completed((uint)c.Arguments.Count);
            }, replace: true);
            commands.Register(698, c => { LinkFoodset(0); return ScenarioCommandResult.Completed((uint)c.Arguments.Count); }, replace: true);
            commands.Register(700, c =>
            {
                if (c.Arguments.Count == 6)
                    SetFoodsetTransform(Float(c, 0), Float(c, 1), Float(c, 2), Float(c, 3), Float(c, 4), Float(c, 5));
                return ScenarioCommandResult.Completed((uint)c.Arguments.Count);
            }, replace: true);
            foreach (var id in new uint[] { 755, 756 })
            {
                var rotation = id == 756;
                commands.Register(id, c =>
                {
                    if (c.Arguments.Count == 4)
                        SetDishTransform(c.RequireLastArgument(), rotation, Float(c, 1), Float(c, 2), Float(c, 3));
                    return ScenarioCommandResult.Completed((uint)c.Arguments.Count);
                }, replace: true);
            }
        }
        private static float Float(NativeCommandContext c, int topOffset) =>
            BitConverter.Int32BitsToSingle(unchecked((int)c.RequireArgument(c.Arguments.Count - 1 - topOffset)));
    }
}
