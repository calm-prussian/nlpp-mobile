using System;

namespace LovePlus.Scenario
{
    /// <summary>3f8690–3f87b4: the shared EventBg child and the separate cinema effects.</summary>
    public static class LovePlusMovieEventCommand
    {
        internal static void Configure(NativeCommandRegistry commands, IScenarioEventBackgroundSpriteSink image,
            IScenarioAudioSink audio, LovePlusScriptGlobalInputs globals)
        {
            foreach (var id in new uint[] { 71, 72, 73, 74, 969 })
                commands.Register(id, context => Execute(context, image, audio, globals), replace: true);
        }

        private static ScenarioCommandResult Execute(NativeCommandContext context,
            IScenarioEventBackgroundSpriteSink image, IScenarioAudioSink audio, LovePlusScriptGlobalInputs globals)
        {
            var count = (uint)context.Arguments.Count;
            var handled = ScenarioCommandResult.Completed(count); // 402394
            var id = context.Operation.function_id;
            if (count == 0 && id != 74) return handled;

            var source = LovePlusFriendSpotVisitCommands.ObserveProcess(context.Runtime);
            if (source?.ProcessPresent == false) return handled;
            var process = LovePlusScriptProcessCommands.GetProcess(context.Runtime);
            if (source == null && process == null) return handled;

            if (id == 74)
            {
                image?.EndEventBackgroundSprite();
                return handled;
            }

            var selector = context.RequireLastArgument();
            switch (id)
            {
                case 71:
                    StartMappedImage(image, LovePlusMovieEventTable.EventHallSelectors, selector);
                    break;
                case 72:
                    StartMappedImage(image, LovePlusMovieEventTable.LiveHouseSelectors, selector);
                    break;
                case 73:
                    StartMovie(context, image, audio, globals, source, process, selector);
                    break;
                case 969:
                    if (selector < LovePlusEventBackgroundSpriteData.Entries.Count)
                        image?.StartEventBackgroundSprite(selector);
                    break;
            }
            return handled;
        }

        private static void StartMappedImage(IScenarioEventBackgroundSpriteSink image, uint[] selectors, uint selector)
        {
            var fallback = selectors.Length - 1;
            image?.StartEventBackgroundSprite(selectors[selector < fallback ? (int)selector : fallback]);
        }

        private static void StartMovie(NativeCommandContext context, IScenarioEventBackgroundSpriteSink image,
            IScenarioAudioSink audio, LovePlusScriptGlobalInputs globals,
            LovePlusFriendSpotVisitCommands.Inputs source, LovePlusLoverScriptProcessState process, uint selector)
        {
            var rows = LovePlusMovieEventTable.Rows;
            var fallback = rows.GetLength(0) - 1;
            var row = selector < fallback ? (int)selector : fallback;
            // The optional +104 child owns the image only. 3611cc starts
            // music before testing replay, background and global Map.
            image?.StartEventBackgroundSprite(rows[row, 0]);
            var music = rows[row, 3];
            if (music == 0)
                audio?.Stop(ScenarioAudioBus.BackgroundMusic, new[] { LovePlusMovieEventTable.StopMilliseconds });
            else
                audio?.PlayEventMusic(rows[row, 4], music == 2, LovePlusMovieEventTable.StopMilliseconds);

            var scene = context.Runtime.SpotVisitContext;
            if ((source?.Replay ?? process?.Replay ?? scene?.Mode) != 0) return;
            var background = source == null ? LovePlusFriendSpotVisitCommands.ProcessBackground(context.Runtime) :
                LovePlusFriendSpotVisitCommands.BackgroundFor(source);
            if (Array.IndexOf(LovePlusMovieEventTable.ExcludedBackgrounds, background) >= 0) return;

            var map = source != null ? LovePlusFriendSpotVisitCommands.MapFor(source) :
                scene != null ? context.GameState : null;
            if (map == null) return;
            var datePresent = globals != null ? globals.DatePresent :
                source != null ? source.DatePresent?.Invoke() : scene?.NativeDateContextPresent;
            var date = datePresent ?? throw new NotSupportedException("The movie visit's Date owner has not been observed.");
            var extra = date && ((source != null ? source.Extra?.Invoke() : scene?.Extra) ??
                throw new NotSupportedException("The movie visit's Process+e5 has not been observed."));
            LovePlusFriendSpotCounts.RecordSpotVisit(map, (int)rows[row, 2], date, extra);
        }
    }
}
