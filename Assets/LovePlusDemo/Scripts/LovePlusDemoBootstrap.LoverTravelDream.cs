using System;
using LovePlus.Models;
using LovePlus.Scenario;
using UnityEngine;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private LovePlusTravelDreamSession travelDreamSession;
        private TravelDreamPump travelDreamPump;
        private LovePlusNativeLipSyncTrack travelDreamLipTrack;
        private bool travelDreamChromeHidden;
        private readonly float[] travelDreamVoiceSamples = new float[1024];
        private void ConfigureTravelDreamRuntime(NativeCommandRegistry commands)
        {
            DisposeTravelDreamRuntime();
            var session = loverTravelSession ?? throw new InvalidOperationException("TripDream needs the active Travel transaction.");
            var runtime = scenarioDriver.Runtime;
            var dream = new LovePlusTravelDreamSession(
                () => new LovePlusTravelDreamPresentation(scenarioArtworkRoot, session.State.NextRandom,
                    ObserveTravelDreamVoice, session.State.NextRandomUnitFloat, uiFont, EnsureMicrophoneService()),
                () => session.Progression.LoverMode.GirlId, () => session.Progression.LoverMode.Appearance);
            travelDreamSession = dream;
            dream.Configure(commands, runtime, CreateScenarioAllWaitTicket);
            LovePlusScriptBackgroundNameCommands.ConfigureForProcess(commands, backgroundPresentation.ResolveNameOnly,
                PresentTravelBackgroundName, () => ReferenceEquals(scenarioDriver?.Runtime, runtime) &&
                    ReferenceEquals(loverTravelSession, session) && scenarioCaptionText != null);
            scenarioPresentation.VoiceStarted += TravelDreamVoiceStarted;
            bool IsCurrent() => ReferenceEquals(travelDreamSession, dream) && ReferenceEquals(loverTravelSession, session) &&
                ReferenceEquals(scenarioDriver?.Runtime, runtime);
            travelDreamPump = gameObject.AddComponent<TravelDreamPump>();
            travelDreamPump.Tick = delta =>
            {
                if (!IsCurrent()) return;
                dream.Advance(delta);
                SyncTravelDreamChromeVisibility();
            };
            travelDreamPump.Failed = error => { if (IsCurrent()) AbortTravel(error.ToString()); };
        }
        private void SyncTravelDreamChromeVisibility()
        {
            var hidden = TravelDreamHidesChrome;
            if (hidden == travelDreamChromeHidden) return;
            travelDreamChromeHidden = hidden;
            RefreshScenarioChromeVisibility();
        }
        private void PresentTravelBackgroundName(int background)
        {
            backgroundSceneNameCatalog ??= LovePlusBackgroundSceneNameCatalog.LoadFromResources();
            scenarioCaptionText.text = backgroundSceneNameCatalog.TryResolve(unchecked((uint)background), out var name)
                ? name : string.Empty;
            if (backgroundPresentation.Current?.Resource != null)
                lastScenarioBackgroundId = backgroundPresentation.Current.Resource.background_id;
        }
        private void TravelDreamVoiceStarted(uint selector)
        { travelDreamLipTrack = LovePlusNativeLipSyncData.Find(selector); }
        private LovePlusTravelDreamPresentation.VoiceFrame ObserveTravelDreamVoice()
        {
            var result = new LovePlusTravelDreamPresentation.VoiceFrame();
            var source = scenarioPresentation?.ActiveVoiceSource ?? dialogueAudioSource;
            if (source == null || source.clip == null || !source.isPlaying) return result;
            result.Playing = true; result.Kind = 4;
            result.Phoneme = travelDreamLipTrack?.MouthAt((int)((long)source.timeSamples * 1000 / source.clip.frequency)) ?? -1;
            // 6d959c observes a560-sample voice window and normalizes its gain.
            // Unity requires a power-of-two output buffer; consume its most
            // recent560 samples, keeping the original peak (not RMS) operation.
            source.GetOutputData(travelDreamVoiceSamples,0);
            var peak = 0f;
            for(var i=travelDreamVoiceSamples.Length-560;i<travelDreamVoiceSamples.Length;i++)
                peak=Mathf.Max(peak,Mathf.Abs(travelDreamVoiceSamples[i]));
            result.Peak = source.volume > 0 ? peak/source.volume : 0;
            return result;
        }
        private void DisposeTravelDreamRuntime()
        {
            if(scenarioPresentation!=null)scenarioPresentation.VoiceStarted-=TravelDreamVoiceStarted;
            if(travelDreamPump!=null) { travelDreamPump.Tick=null;travelDreamPump.Failed=null;Destroy(travelDreamPump);travelDreamPump=null; }
            var dream = travelDreamSession;
            travelDreamSession = null;
            travelDreamLipTrack = null;
            dream?.Dispose();
            if (travelDreamChromeHidden)
            {
                travelDreamChromeHidden = false;
                RefreshScenarioChromeVisibility();
            }
        }
        private sealed class TravelDreamPump : MonoBehaviour
        {
            public Action<float> Tick;
            public Action<Exception> Failed;
            private void Update()
            {
                try { Tick?.Invoke(Mathf.Floor(Time.unscaledDeltaTime*1000)*.001f); }
                catch(Exception error) { enabled=false;Failed?.Invoke(error); }
            }
        }
    }
}
