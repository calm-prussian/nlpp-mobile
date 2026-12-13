using System;
using LovePlus.Scenario;
using UnityEngine;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        /// <summary>Reuse the initialized game's TalkWindow without sharing its playback state.</summary>
        public LovePlusDreamDialogueUi CreateDreamDialogueUi(
            RectTransform parent,
            AudioSource voice,
            Font font = null,
            LovePlusDialogueTextResolver resolver = null, bool subtitles = false)
        {
            if (dialogueRoot == null)
                throw new InvalidOperationException("Dream playback requires the initialized game dialogue template.");
            var dialogue = new LovePlusDreamDialogueUi(parent, dialogueRoot, voice,
                font != null ? font : uiFont, resolver ?? dialogueTextResolver, subtitles);
            if (gameSettings != null)
                dialogue.Presenter.SetTypewriterSpeed(gameSettings.TypewriterCharactersPerSecond);
            return dialogue;
        }
    }
}
