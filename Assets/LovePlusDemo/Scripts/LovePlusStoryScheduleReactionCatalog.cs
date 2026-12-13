using System;
using System.Collections.Generic;
using System.Linq;

namespace LovePlus.Demo
{
    public sealed class LovePlusStoryScheduleReactionRoute
    {
        internal LovePlusStoryScheduleReactionRoute(
            string actionId,
            int heroineIndex,
            string scriptPrefix,
            int objectIndex,
            int minimumGrade,
            int maximumGrade,
            ulong originalToken)
        {
            ActionId = actionId;
            HeroineIndex = heroineIndex;
            ScriptPrefix = scriptPrefix;
            ObjectIndex = objectIndex;
            MinimumGrade = minimumGrade;
            MaximumGrade = maximumGrade;
            OriginalToken = originalToken;
        }

        public string ActionId { get; }
        public int HeroineIndex { get; }
        public string ScriptPrefix { get; }
        public int ObjectIndex { get; }
        public int MinimumGrade { get; }
        public int MaximumGrade { get; }
        public ulong OriginalToken { get; }
        public string SceneId => $"lp2:script:{ScriptPrefix}142";
        public string SceneKey => $"schedule-reaction-{ScriptPrefix}-{ObjectIndex}";
        public string ScenarioIrFile =>
            $"script_{ScriptPrefix}142_object{ObjectIndex}.scenario.json";

        public bool Matches(string actionId, int grade) =>
            string.Equals(ActionId, actionId, StringComparison.Ordinal) &&
            grade >= MinimumGrade &&
            grade <= MaximumGrade;
    }

    /// <summary>
    /// Legacy packaged reaction fixtures, not a production event selector.
    /// Friend Estimate's native exit returns to process 5c without appending
    /// these scripts. Keep the assets for isolated inspection, never dispatch
    /// this grade-based fallback from the game loop.
    /// </summary>
    public static class LovePlusStoryScheduleReactionCatalog
    {
        private static readonly LovePlusStoryScheduleReactionRoute[] Routes =
            CreateRoutes().ToArray();

        public static IReadOnlyList<LovePlusStoryScheduleReactionRoute> All => Routes;

        public static LovePlusStoryScheduleReactionRoute Resolve(
            string actionId,
            int grade)
        {
            if (grade < 0 || grade > 4)
            {
                throw new ArgumentOutOfRangeException(nameof(grade));
            }
            return Routes.FirstOrDefault(value => value.Matches(actionId, grade));
        }

        public static LovePlusDemoSceneDefinition CreateSceneDefinition(
            LovePlusStoryScheduleReactionRoute route)
        {
            if (route == null)
            {
                throw new ArgumentNullException(nameof(route));
            }
            var dependencies = route.ScriptPrefix == "a"
                ? new[]
                {
                    new LovePlusDemoScenarioDependency(
                        "lp2:script:a800", "script_a800_object0.scenario.json")
                }
                : Array.Empty<LovePlusDemoScenarioDependency>();
            return new LovePlusDemoSceneDefinition(
                route.SceneKey,
                $"schedule-reaction:{route.ScriptPrefix}:{route.ObjectIndex}",
                route.SceneId,
                route.ObjectIndex,
                route.ScenarioIrFile,
                $"日程结算短反应　{route.ScriptPrefix}142/object{route.ObjectIndex}",
                "日程结算短反应",
                presentsChoice: false,
                includedInStoryRoute: false,
                visibleInSceneSelect: false,
                openingCharacter: route.HeroineIndex,
                requiredStoryCharacter: route.HeroineIndex,
                dependencies: dependencies);
        }

        private static IEnumerable<LovePlusStoryScheduleReactionRoute> CreateRoutes()
        {
            foreach (var heroine in new[]
                     {
                         new
                         {
                             Action = "original-0c",
                             Index = 0,
                             Prefix = "t",
                             RouteHigh = 0x14008e00u
                         },
                         new
                         {
                             Action = "original-0d",
                             Index = 1,
                             Prefix = "k",
                             RouteHigh = 0x0b008e00u
                         },
                         new
                         {
                             Action = "original-0e",
                             Index = 2,
                             Prefix = "a",
                             RouteHigh = 0x01008e00u
                         }
                     })
            {
                yield return Route(heroine.Action, heroine.Index, heroine.Prefix,
                    heroine.RouteHigh, objectIndex: 170, routeId: 0xd7,
                    minimumGrade: 0, maximumGrade: 0);
                yield return Route(heroine.Action, heroine.Index, heroine.Prefix,
                    heroine.RouteHigh, objectIndex: 165, routeId: 0xd2,
                    minimumGrade: 1, maximumGrade: 1);
                yield return Route(heroine.Action, heroine.Index, heroine.Prefix,
                    heroine.RouteHigh, objectIndex: 155, routeId: 0xc8,
                    minimumGrade: 2, maximumGrade: 3);
                yield return Route(heroine.Action, heroine.Index, heroine.Prefix,
                    heroine.RouteHigh, objectIndex: 160, routeId: 0xcd,
                    minimumGrade: 4, maximumGrade: 4);
            }
        }

        private static LovePlusStoryScheduleReactionRoute Route(
            string actionId,
            int heroineIndex,
            string scriptPrefix,
            uint routeHigh,
            int objectIndex,
            byte routeId,
            int minimumGrade,
            int maximumGrade) =>
            new LovePlusStoryScheduleReactionRoute(
                actionId,
                heroineIndex,
                scriptPrefix,
                objectIndex,
                minimumGrade,
                maximumGrade,
                ((ulong)routeHigh << 32) | ((ulong)routeId << 24) | 0x00040000ul);
    }
}
