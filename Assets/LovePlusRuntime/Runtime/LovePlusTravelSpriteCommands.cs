using System;
using System.Runtime.CompilerServices;

namespace LovePlus.Scenario
{
    public interface IScenarioExplicitEventSpriteSink : IScenarioEventSpriteSink
    {
        void StartEventSprite(uint selector, uint girl, uint season, int variant, bool display);
    }

    public static class LovePlusTravelSpriteCommands
    {
        public sealed class Inputs
        {
            public byte Replay;
            public Func<int> Month;
            public Func<uint> CurrentGirl;
            public Func<int> LiveHairFamily;
            //Null means a proven absent Process+dc. A present owner must
            //supply730328's selected header descriptor, not a stream cursor.
            public Func<LovePlusCoordinateAppearance> ReplayHeaderAppearance;
            public Func<uint, LovePlusCoordinateAppearance> Appearance;
            public Action Validate;
        }
        private static readonly ConditionalWeakTable<ScenarioRuntime, Inputs> owners = new ConditionalWeakTable<ScenarioRuntime, Inputs>();

        public static void Bind(ScenarioRuntime runtime, Inputs input)
        {
            if (runtime == null || input == null || input.Month == null || input.Appearance == null || input.Validate == null)
                throw new ArgumentNullException();
            owners.Remove(runtime); owners.Add(runtime, input);
        }

        public static void Configure(NativeCommandRegistry commands, IScenarioEventSpriteSink sprite,
            IScenarioBackgroundSink background)
        {
            commands.Register(421, context =>
            {
                var count = context.Arguments.Count;
                if (count < 2) return ScenarioCommandResult.Completed((uint)count);
                if (!owners.TryGetValue(context.Runtime, out var input))
                {
                    if (sprite != null) throw new NotSupportedException("Travel CG needs its actual ScriptProcess inputs.");
                    return ScenarioCommandResult.Completed((uint)count);
                }
                input.Validate();
                var girl = context.RequireLastArgument();
                var variant = 1;
                if (input.Replay == 1)
                {
                    if (input.ReplayHeaderAppearance != null)
                    {
                        var look = input.ReplayHeaderAppearance() ?? throw new NotSupportedException("The actual replay header appearance is unknown.");
                        variant = LovePlusLoverDatePreferences.HairLength(girl, look.Hair);
                    }
                }
                else if (input.LiveHairFamily != null) variant = input.LiveHairFamily();
                if (sprite != null)
                {
                    if (!(sprite is IScenarioExplicitEventSpriteSink explicitSprite))
                        throw new NotSupportedException("Travel CG renderer does not accept the original season/hair tuple.");
                    explicitSprite.StartEventSprite(context.RequireArgument(count - 2), girl,
                        (uint)LovePlusTravelSpriteRules.TravelSeasonMask(input.Month()), variant,
                        count < 3 || context.RequireArgument(count - 3) != 0);
                }
                (background as IScenarioBackgroundVisibilitySink)?.SetBackgroundVisible(false);
                return ScenarioCommandResult.Completed((uint)count);
            }, replace: true);
            commands.Register(422, context =>
            {
                if (!owners.TryGetValue(context.Runtime, out var input))
                {
                    if (sprite != null) throw new NotSupportedException("Travel CG release needs its actual ScriptProcess owner.");
                    return ScenarioCommandResult.Completed((uint)context.Arguments.Count);
                }
                input.Validate();
                sprite?.EndEventSprite();
                (background as IScenarioBackgroundVisibilitySink)?.SetBackgroundVisible(true);
                return ScenarioCommandResult.Completed((uint)context.Arguments.Count);
            }, replace: true);
            commands.Register(423, context =>
            {
                if (!owners.TryGetValue(context.Runtime, out var input)) return ScenarioCommandResult.Completed(0);
                input.Validate();
                var girl = context.Arguments.Count != 0 ? context.RequireLastArgument() : input.CurrentGirl?.Invoke() ?? uint.MaxValue;
                if (girl >= 3) return ScenarioCommandResult.Completed(0);
                var look = input.Appearance(girl);
                if (look == null) return ScenarioCommandResult.Completed(0);
                var body = unchecked((short)look.Cloth[0]);
                var distance = LovePlusTravelSpriteRules.SquaredSkinDistance((int)girl,
                    unchecked((byte)look.Color[0]), unchecked((byte)look.Color[1]), unchecked((byte)look.Color[2]));
                if (distance >= 401) return ScenarioCommandResult.Completed(0);
                var family = LovePlusVisibleFashion.BodyFamily(girl, body);
                var display = LovePlusTravelSpriteRules.CanDisplay(body, family, input.Month(), unchecked((short)look.Hair),
                    () => LovePlusLoverDateAccessories.GetHair(girl,
                        LovePlusLoverDatePreferences.HairLength(girl, unchecked((short)look.Hair)), 13)?.selector ?? -1,
                    distance);
                return ScenarioCommandResult.Completed(display ? 1u : 0u);
            }, replace: true);
        }
    }
}
