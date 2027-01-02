using System;
using System.Collections;
using System.Collections.Generic;
using LovePlus.Models;
using LovePlus.Scenario;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private LovePlusPhotographyFeedback loverPhotographyFeedback;
        private LovePlusPhotographyLifecycle loverPhotographyLifecycle;
        private LovePlusPhotographyInput loverPhotographyMicInput;
        private LovePlus.Content.LovePlusMicrophoneService.Lease loverPhotographyMicLease;
        private LovePlusNativeGazeController loverPhotographyGaze;
        private Func<Vector3?> loverPhotographyPreviousHeadTarget, loverPhotographyPreviousEyeTarget;
        private Func<Vector3?> loverPhotographyHeadTarget, loverPhotographyEyeTarget;
        private LovePlusNativeBoneMatrices loverPhotographyMatrices;
        private Dictionary<int,Transform> loverPhotographyBones;
        private bool loverPhotographyShutterObserved, loverPhotographyHeadHit, loverPhotographyChestHit, loverPhotographyHipHit;
        private double loverPhotographyCloseStarted = -1;
        private int? loverPhotographyPendingTextRecognitionId;
        private Image loverPhotographyWhiteFadeOverlay;
        private Coroutine loverPhotographyWhiteFadeCoroutine;

        private bool InitializeLoverPhotographyFeedback(LovePlusPhotographySession owner)
        {
            if (!owner.HasFeedbackPersonality || loverPhotographyFeedback != null) return false;
            var visual = scenarioFashionSession.ActiveVisual;
            if (visual == null) throw new InvalidOperationException("摄影反馈角色尚未加载。");
            loverPhotographyGaze = visual.GetComponent<LovePlusNativeGazeController>();
            if (loverPhotographyGaze == null || !loverPhotographyGaze.IsBound)
                throw new InvalidOperationException("摄影反馈缺少原骨骼注视宿主。");
            loverPhotographyMatrices = LovePlusNativeBoneMatrices.Bind(visual);
            loverPhotographyBones = visual.GetComponent<LovePlusModelIdentity>().BoneTransforms();
            foreach (var bone in new[]{0x21,0x15,0x14,0x0c})
                if (!loverPhotographyBones.ContainsKey(bone)) throw new InvalidOperationException("摄影区域骨骼缺失："+bone);
            loverPhotographyFeedback = new LovePlusPhotographyFeedback(owner.Girl,owner.FeedbackPersonality,
                (int)owner.Difficulty,owner.Pose,owner.DurationSeconds,owner.FeedbackSettings[9],owner.FeedbackSettings[10]);
            loverPhotographyLifecycle = new LovePlusPhotographyLifecycle();
            loverPhotographyMicInput = new LovePlusPhotographyInput();
            loverPhotographyMicInput.ObserveRecognitionActive(true);
            var mic = EnsureMicrophoneService();
            mic.Asr.ClearPendingTranscripts();
            loverPhotographyMicLease?.Dispose();
            loverPhotographyMicLease = mic.AcquireLease(
                "lover-photography",
                needBlow: true,
                needSpeech: true,
                LovePlusPhotographyTextInput.DefaultJapanesePrompt,
                LovePlusPhotographyTextInput.DefaultChinesePrompt);
            loverPhotographyPreviousHeadTarget = loverPhotographyGaze.HeadTargetWorld;
            loverPhotographyPreviousEyeTarget = loverPhotographyGaze.EyeTargetWorld;
            loverPhotographyGaze.HeadTargetWorld = () => loverPhotographyHeadTarget?.Invoke();
            loverPhotographyGaze.EyeTargetWorld = () => loverPhotographyEyeTarget?.Invoke();
            loverPhotographyPendingTextRecognitionId = null;
            scenarioFashionSession.SetAutomaticMotionReturn(false);
            ApplyLoverPhotographyFeedbackMotion(new LovePlusPhotographySpeechPlan.Motion(loverPhotographyFeedback.Action.PreviousMotion,1000,0));
            CreateLoverPhotographySpeechPanel(OnLoverPhotographyTextRecognized);
            return true;
        }

        private void OnLoverPhotographyTextRecognized(int recognitionId)
        {
            if (loverPhotographyFeedback == null || loverPhotographyFeedback.Suspended) return;
            loverPhotographyPendingTextRecognitionId = recognitionId;
            loverPhotographyFeedback.Recognize(recognitionId);
        }
        private IEnumerator RunLoverPhotographyFeedback(LovePlusPhotographySession owner, ScenarioRuntime runtime, Func<bool> current)
        {
            var previous = Time.realtimeSinceStartupAsDouble;
            yield return null; //native950 installs its real ticket after the callback.
            while (current() && loverPhotographyFeedback != null && !owner.IsFinished)
            {
                var now = Time.realtimeSinceStartupAsDouble;
                var seconds = (float)Math.Min(.066666666,Math.Max(0,now-previous));
                previous = now;
                Exception frameError = null;
                try
                {
                var visual = scenarioFashionSession.ActiveVisual;
                var actorMatrix = cameraPresentation.PhotographyActorMatrix(visual.transform);
                Matrix4x4 Bone(int id) => actorMatrix * loverPhotographyMatrices.World(loverPhotographyBones[id]);
                float[] Values(Matrix4x4 value)
                {
                    var result = new float[16];
                    for (var row=0;row<4;row++) for (var col=0;col<4;col++) result[row*4+col]=value[row,col];
                    return result;
                }
                float[] Point(Vector3 value) => new[]{value.x,value.y,value.z};
                cameraPresentation.PhotographyWorldPose(out var cameraWorld,out var targetWorld);
                var camera = cameraPresentation.PhotographyNativeOrigin(cameraWorld);
                var target = cameraPresentation.PhotographyNativeOrigin(targetWorld);
                var nativeMotion = scenarioFashionSession.MotionOwner;
                var completed = loverPhotographyFeedback.ActionNumber == 151
                    ? scenarioFashionSession.PollMotionCompletion(true) : scenarioFashionSession.IsMotionComplete;
                var model = new LovePlusPhotographyActionWait.ModelStatus(nativeMotion?.Kind==1,completed,
                    nativeMotion != null && !nativeMotion.Blending && !nativeMotion.HasPrevious && nativeMotion.Phase != 0 &&
                    (nativeMotion.PropertyRaw==1 || nativeMotion.PropertyRaw==2&&nativeMotion.Phase==2 || nativeMotion.PropertyRaw==4),
                    scenarioFashionSession.IsMotionResourceReady(1169),
                    scenarioFashionSession.IsMotionResourceReady(1170));
                var settings = owner.FeedbackSettings;
                var audioBusy = scenarioPresentation.IsVoiceSequencePlaying;
                var hasLiveRec = false;
                var liveRecId = -1;
                var liveRecSpeechAmp = 0;
                var sustainedBlow = false;
                var event15WithAmp = false;
                if (loverPhotographyMicInput != null && !loverPhotographyFeedback.Suspended)
                {
                    if (microphoneService != null && !audioBusy)
                    {
                        while (microphoneService.Asr.TryDequeueTranscript(out var transcript))
                        {
                            if (LovePlusPhotographyTextInput.TryMatchTranscript(transcript, out var matchedId))
                            {
                                microphoneService.Asr.RecordMatchResult(transcript.UtteranceSequence, matched: true);
                                hasLiveRec = true;
                                liveRecId = matchedId;
                                liveRecSpeechAmp = microphoneService.ResolveTranscriptSpeechAmplitude(in transcript);
                                break;
                            }
                            microphoneService.Asr.RecordMatchResult(transcript.UtteranceSequence, matched: false);
                        }
                    }
                    if (!hasLiveRec && !audioBusy && loverPhotographyPendingTextRecognitionId.HasValue)
                    {
                        hasLiveRec = true;
                        liveRecId = loverPhotographyPendingTextRecognitionId.Value;
                        liveRecSpeechAmp = LovePlusPhotographyInput.SyntheticSpeechAmplitude;
                        loverPhotographyPendingTextRecognitionId = null;
                    }
                    var amp10 = microphoneService != null &&
                                gameSettings != null &&
                                gameSettings.EnableMicrophoneBlow &&
                                !microphoneService.IsHardwareLoudspeakerEchoActive
                        ? microphoneService.Processor.CopyAmplitudeHistory10()
                        : new int[10];
                    amp10 = LovePlusPhotographyInput.ResolveRecognitionAmplitudeWindow(
                        amp10, hasLiveRec, liveRecSpeechAmp);
                    loverPhotographyMicInput.Update(
                        recognizerPresent: true,
                        hasRecognitionResult: hasLiveRec,
                        recognitionId: liveRecId,
                        amplitudeSamples: amp10,
                        seconds: seconds);
                    if (hasLiveRec)
                        loverPhotographyFeedback.Recognize(liveRecId);
                    sustainedBlow = loverPhotographyMicInput.SustainedAmplitude;
                    event15WithAmp = loverPhotographyMicInput.EventFifteenWithAmplitude;
                }
                var input = new LovePlusPhotographyFeedback.Input
                {
                    Seconds=seconds, HeadMatrix=Values(Bone(0x21)), HipPosition=Point(Bone(0x0c).GetColumn(3)),
                    CameraPosition=Point(camera),CameraTarget=Point(target),
                    ActorYawRadians=Mathf.Atan2(actorMatrix[0,2],actorMatrix[2,2]),
                    AudioBusy=audioBusy,Model=model,
                    HeadHit=loverPhotographyHeadHit,ChestHit=loverPhotographyChestHit,HipHit=loverPhotographyHipHit,
                    LoadedDateRecordCount=owner.Pose<6?(byte?)owner.FeedbackDateRecordCount:null,
                    ZoomChanging=cameraPresentation.PhotographyZoomChanged,DetectionLevel=cameraPresentation.PhotographyNoticeLevel,
                    Shutter=loverPhotographyShutterObserved,Cone=settings[6],ShutterReduction=settings[7],
                    SustainedAmplitude=sustainedBlow,EventFifteenWithAmplitude=event15WithAmp
                };
                RefreshLoverPhotographyZoomLabel();
                var result = loverPhotographyFeedback.Step(input);
                loverPhotographyShutterObserved=false;
                ApplyLoverPhotographyFrame(result);
                if (!current()) yield break;
                owner.ObserveFeedbackEmotion(loverPhotographyFeedback.Emotion.Value);
                //1ce458 follows1866d8. The resulting hit bytes are consumed by
                //the next feedback frame, using animated native bone matrices.
                var hits = LovePlusPhotographyAim.Observe(Point(camera),Point(target),
                    new[]{Values(Bone(0x21)),Values(Bone(0x14)),Values(Bone(0x0c))});
                loverPhotographyHeadHit=hits[0];loverPhotographyChestHit=hits[1];loverPhotographyHipHit=hits[2];
                loverPhotographyLifecycle.Advance(seconds,loverPhotographyFeedback,owner.Remaining,
                    scenarioPresentation.IsVoiceSequencePlaying,loverPhotographyCloseStarted>=0&&now-loverPhotographyCloseStarted>=1.5);
                if (loverPhotographyLifecycle.CloseRequested && loverPhotographyCloseStarted<0)
                { loverPhotographyCloseStarted=now; loverPhotographySpeechPanel.SetActive(false); }
                var remaining = loverPhotographyFeedback.Clock.Remaining;
                loverPhotographyCountdown.text = loverPhotographyLifecycle.Phase == 8
                    ? (remaining >= 100000f ? "" : $"{Math.Ceiling(remaining)} 秒")
                    : "正在结束拍摄";
                }
                catch (Exception error) { frameError = error; }
                if (frameError != null)
                { if (current()) ReportLoverPhotographyFailure(runtime, frameError); yield break; }
                if (!current()) yield break;
                if (loverPhotographyLifecycle.IsCompleted) { FinishLoverPhotography(); yield break; }
                yield return null;
            }
        }
        private void ApplyLoverPhotographyFrame(LovePlusPhotographyFeedback.Output output)
        {
            foreach(var command in output.Gaze)
            {
                Func<Vector3?> target=null;
                if(command.FollowCamera) target=()=>worldCamera.transform.position;
                else if(command.Target!=null)
                { var p=command.Target; var world=cameraPresentation.PhotographyWorldPoint(new Vector3(p[0],p[1],p[2])); target=()=>world; }
                if(command.Eyes)
                { loverPhotographyEyeTarget=target; loverPhotographyGaze.State.SetEyes(target!=null,0); loverPhotographyGaze.State.SetDirection(target==null?19:18); }
                else { loverPhotographyHeadTarget=target; loverPhotographyGaze.State.SetHead(target!=null,0); }
            }
            if(output.UpperRegion.HasValue)
            { var motion=output.UpperRegion.Value; scenarioFashionSession.SetMotionRegionControl(ScenarioMotionRegion.Upper,new[]{(uint)motion.DelayMilliseconds,(uint)motion.BlendMilliseconds,(uint)motion.Selector}); }
            if(output.RestoreBaselineFace) ApplyLoverPhotographyFeedbackFace(output.BaselineFace,0);
            if(output.ReleaseMotion) scenarioFashionSession.MotionOwner?.ReleasePhase();
            foreach(var motion in output.BeforeMotions) ApplyLoverPhotographyFeedbackMotion(motion);
            if(output.Face>=0) ApplyLoverPhotographyFeedbackFace(output.Face,output.FaceSecondary);
            if(output.FaceColor.HasValue && (output.RestoreBaselineFace||output.Face>=0))
                loverPhotographyGaze.State.FaceColor.LockStrength(output.FaceColor.Value,1000);
            foreach(var motion in output.AfterMotions) ApplyLoverPhotographyFeedbackMotion(motion);
            if(output.FinishCommands!=null) foreach(var command in output.FinishCommands)
            {
                var a=command.Arguments;
                if(command.NativeAddress==0x1fe804) ApplyLoverPhotographyFeedbackMotion(new LovePlusPhotographySpeechPlan.Motion(a[0],a[1],a[2]));
                else if(command.NativeAddress==0x1fc670) ApplyLoverPhotographyFeedbackFace(a[0],a[1]);
                else if(command.NativeAddress==0x1fccb4) loverPhotographyGaze.State.FaceColor.LockStrength(output.FaceColor??0,1000);
                else throw new NotSupportedException("摄影收尾呈现未恢复："+command.NativeAddress.ToString("x"));
            }
            if(output.WhiteFadeOut.HasValue)
                ApplyLoverPhotographyWhiteFade(output.WhiteFadeOut.Value, output.WhiteFadeMilliseconds);
            if(output.Voice>=0) PlayLoverPhotographyFeedbackVoice(output.Voice);
        }
        private void ApplyLoverPhotographyWhiteFade(bool fadeOut, int durationMilliseconds)
        {
            if (loverPhotographyRoot == null) return;
            if (loverPhotographyWhiteFadeOverlay == null)
            {
                var overlay = CreateRectObject("Photography Close White Fade", loverPhotographyRoot.transform);
                Stretch((RectTransform)overlay.transform);
                overlay.transform.SetAsFirstSibling();
                loverPhotographyWhiteFadeOverlay = overlay.AddComponent<Image>();
                loverPhotographyWhiteFadeOverlay.color = new Color(1f, 1f, 1f, 0f);
                loverPhotographyWhiteFadeOverlay.raycastTarget = false;
            }
            if (loverPhotographyWhiteFadeCoroutine != null)
            {
                StopCoroutine(loverPhotographyWhiteFadeCoroutine);
                loverPhotographyWhiteFadeCoroutine = null;
            }
            loverPhotographyWhiteFadeCoroutine = StartCoroutine(
                RunLoverPhotographyWhiteFade(fadeOut ? 1f : 0f, Mathf.Max(0.001f, durationMilliseconds * 0.001f)));
        }
        private IEnumerator RunLoverPhotographyWhiteFade(float targetAlpha, float durationSeconds)
        {
            if (loverPhotographyWhiteFadeOverlay == null) yield break;
            var startAlpha = loverPhotographyWhiteFadeOverlay.color.a;
            var elapsed = 0f;
            while (elapsed < durationSeconds && loverPhotographyWhiteFadeOverlay != null)
            {
                elapsed += Time.unscaledDeltaTime;
                var alpha = Mathf.Lerp(startAlpha, targetAlpha, Mathf.Clamp01(elapsed / durationSeconds));
                loverPhotographyWhiteFadeOverlay.color = new Color(1f, 1f, 1f, alpha);
                yield return null;
            }
            if (loverPhotographyWhiteFadeOverlay != null)
                loverPhotographyWhiteFadeOverlay.color = new Color(1f, 1f, 1f, targetAlpha);
            loverPhotographyWhiteFadeCoroutine = null;
        }
        private void ReleaseLoverPhotographyFeedback()
        {
            loverPhotographyMicLease?.Dispose();
            loverPhotographyMicLease = null;
            loverPhotographyMicInput = null;
            loverPhotographyPendingTextRecognitionId = null;
            if(loverPhotographyFeedback==null)return;
            if (loverPhotographyWhiteFadeCoroutine != null)
            {
                StopCoroutine(loverPhotographyWhiteFadeCoroutine);
                loverPhotographyWhiteFadeCoroutine = null;
            }
            if (loverPhotographyWhiteFadeOverlay != null)
            {
                if (Application.isPlaying) Destroy(loverPhotographyWhiteFadeOverlay.gameObject);
                else DestroyImmediate(loverPhotographyWhiteFadeOverlay.gameObject);
                loverPhotographyWhiteFadeOverlay = null;
            }
            ReleaseLoverPhotographySpeechPanel();
            if(loverPhotographyGaze!=null)
            {
                loverPhotographyGaze.HeadTargetWorld=loverPhotographyPreviousHeadTarget;
                loverPhotographyGaze.EyeTargetWorld=loverPhotographyPreviousEyeTarget;
                loverPhotographyGaze.State.SetHead(false,0); loverPhotographyGaze.State.SetEyes(false,0);
                loverPhotographyGaze.State.SetDirection(-1); loverPhotographyGaze.State.FaceColor.UnlockStrength();
            }
            scenarioFashionSession?.SetAutomaticMotionReturn(true);
            loverPhotographyFeedback=null;loverPhotographyLifecycle=null;loverPhotographyGaze=null;
            loverPhotographyHeadTarget=null;loverPhotographyEyeTarget=null;loverPhotographyPreviousHeadTarget=null;loverPhotographyPreviousEyeTarget=null;
            loverPhotographyMatrices=null;loverPhotographyBones=null;loverPhotographyCloseStarted=-1;
            loverPhotographyShutterObserved=loverPhotographyHeadHit=loverPhotographyChestHit=loverPhotographyHipHit=false;
        }

        private GameObject loverPhotographySpeechPanel;
        private InputField loverPhotographySpeechInput;
        private Text loverPhotographySpeechStatus;
        private Action<int> loverPhotographyRecognizedText;

        // Bind only after the actual Task88 feedback owner is initialized. This
        // presentation adapter never chooses an action or manufactures amplitude.
        private void CreateLoverPhotographySpeechPanel(Action<int> recognizedText)
        {
            if (recognizedText == null) throw new ArgumentNullException(nameof(recognizedText));
            ReleaseLoverPhotographySpeechPanel();
            loverPhotographyRecognizedText = GuardLoverPhotographyCallback<int>(recognizedText);
            loverPhotographySpeechPanel = CreateRectObject("Photography Speech", loverPhotographyRoot.transform);
            var panelRect = (RectTransform)loverPhotographySpeechPanel.transform;
            panelRect.anchorMin = panelRect.anchorMax = new Vector2(.5f, .5f);
            panelRect.sizeDelta = new Vector2(280, 234);
            panelRect.anchoredPosition = new Vector2(0, -5);
            var background = loverPhotographySpeechPanel.AddComponent<Image>();
            background.color = new Color(1f, .985f, .96f, .97f);
            AddText("Title", panelRect, "对她说", 15, Ink, new Vector2(0, 91), new Vector2(250, 26), TextAnchor.MiddleCenter);
            loverPhotographySpeechInput = CreateScriptBankInput(panelRect, "Photography Speech Input",
                "输入中日呼唤，如：看这边 / こっち", 32, InputField.ContentType.Standard);
            var inputRect = (RectTransform)loverPhotographySpeechInput.transform;
            inputRect.anchorMin = inputRect.anchorMax = new Vector2(.5f, .5f);
            inputRect.anchoredPosition = new Vector2(-29, 53);
            inputRect.sizeDelta = new Vector2(184, 32);
            loverPhotographySpeechInput.textComponent.fontSize = 12;
            ((Text)loverPhotographySpeechInput.placeholder).fontSize = 11;
            CreateSizedTextButton(panelRect, "说出", new Vector2(99, 53), new Vector2(50, 32), 12,
                GuardLoverPhotographyAction(SubmitLoverPhotographyText), buttonOwnsVisuals: true).name = "Photography Speech Submit";
            var labels = new[] { "看这边", "拍照啦", "喜欢你", "摆个姿势", "放轻松", "很好" };
            var ids = new[] { 9, 8, 10, 16, 22, 25 }; // Original44-word descriptor, zero-based IDs.
            for (var index = 0; index < ids.Length; index++)
            {
                var id = ids[index];
                CreateSizedTextButton(panelRect, labels[index],
                    new Vector2((index % 3 - 1) * 86, 9 - index / 3 * 36), new Vector2(80, 30), 11,
                    GuardLoverPhotographyAction(() => SubmitLoverPhotographyRecognition(id)), buttonOwnsVisuals: true).name = "Photography Word " + id;
            }
            loverPhotographySpeechStatus = AddText("Speech Status", panelRect, string.Empty, 11, Ink,
                new Vector2(0, -64), new Vector2(252, 32), TextAnchor.MiddleCenter);
            CreateSizedTextButton(panelRect, "返回相机", new Vector2(0, -98), new Vector2(110, 30), 12,
                GuardLoverPhotographyAction(() => loverPhotographySpeechPanel.SetActive(false)), buttonOwnsVisuals: true).name = "Photography Speech Close";
            loverPhotographySpeechPanel.SetActive(false);
        }

        private void ShowLoverPhotographySpeechPanel()
        {
            var rect = (RectTransform)loverPhotographySpeechPanel.transform;
            var parent = (RectTransform)rect.parent;
            var scale = Mathf.Min(1f, (parent.rect.width - 12f) / 280f,
                (parent.rect.height - 24f) / 234f);
            rect.localScale = Vector3.one * Mathf.Max(.1f, scale);
            rect.SetAsLastSibling();
            loverPhotographySpeechPanel.SetActive(true);
        }

        private void SubmitLoverPhotographyText()
        {
            if (!LovePlusPhotographyTextInput.TryRecognize(loverPhotographySpeechInput.text, out var id))
            {
                loverPhotographySpeechStatus.text = "试试下方的呼唤，或输入中文 / 日语指令。";
                return;
            }
            SubmitLoverPhotographyRecognition(id);
        }
        private void SubmitLoverPhotographyRecognition(int recognitionId)
        {
            loverPhotographySpeechInput.text = LovePlusPhotographyTextInput.OriginalWord(recognitionId);
            loverPhotographyRecognizedText(recognitionId);
            loverPhotographySpeechPanel.SetActive(false);
        }
        private void ReleaseLoverPhotographySpeechPanel()
        {
            loverPhotographyRecognizedText = null;
            if (loverPhotographySpeechPanel != null) loverPhotographySpeechPanel.SetActive(false);
            if (loverPhotographySpeechPanel != null)
            {
                if (Application.isPlaying) Destroy(loverPhotographySpeechPanel);
                else DestroyImmediate(loverPhotographySpeechPanel);
            }
            loverPhotographySpeechPanel = null;
            loverPhotographySpeechInput = null;
            loverPhotographySpeechStatus = null;
        }
        private void ApplyLoverPhotographyFeedbackMotion(LovePlusPhotographySpeechPlan.Motion motion)
        {
            if (scenarioFashionSession == null || !scenarioFashionSession.HasVisiblePublishedAppearance)
                throw new InvalidOperationException("摄影动作的角色尚未就绪。");
            var selector = unchecked((uint)motion.Selector);
            scenarioFashionSession.PlayMotion(selector, false,
                new[] { unchecked((uint)motion.DelayMilliseconds), unchecked((uint)motion.BlendMilliseconds), selector });
        }
        private void ApplyLoverPhotographyFeedbackFace(int selector, int secondary)
        {
            //1fc670 accepts only its actual primary-face bank0. Delay and
            //strength are separate stack arguments,0ms and50percent here.
            if (secondary != 0 || selector < 0 || selector >= 64) return;
            scenarioFashionSession.ApplyFace(new LovePlusFaceCommand((uint)selector, false,
                new[] { 50u, 0u, (uint)selector }));
        }
        private void PlayLoverPhotographyFeedbackVoice(int voice)
        {
            var started = false;
            void Started(uint id) { if (id == (uint)voice) started = true; }
            scenarioPresentation.VoiceStarted += Started;
            try { scenarioPresentation.PlayVoice((uint)voice); }
            finally { scenarioPresentation.VoiceStarted -= Started; }
            if (!started) throw new InvalidOperationException("摄影回应的语音未能播放：" + voice);
        }
    }
}
