using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using LovePlus.AI;
using LovePlus.Scenario;
using UnityEngine;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private LovePlusAiDiagnostics aiDiagnostics;
        private uint? aiFace;
        private string aiExpression = "neutral", aiMotion = "idle";
        private LovePlusCommittedFashionState aiOriginalOutfit;
        private LovePlusFashionAppearanceState aiOriginalAppearance;
        private LovePlusAiPerformanceCatalog aiPerformance;
        private float aiMotionDuration;
        private double aiMotionExpires, aiFaceExpires;

        private string AiExpressionName(string value) =>
            LovePlusAiPerformanceCatalog.TryFace(value, out var selector)
                ? aiPerformance?.Face(aiGirl, selector).label ?? "普通" : "普通";

        private string AiMotionName(string value) => value == "idle" ? "会话待机" : value == "stand" ? "站立待机" :
            LovePlusAiPerformanceCatalog.TryMotion(value, out var selector)
                ? aiPerformance?.Motion(aiGirl, selector).label ?? "动作" : "会话待机";

        private void ShowAiConfiguration()
        {
            if (aiPanel == null) return;
            var options = new List<(string, Action)> {
                ("切换女友", ShowAiGirls),
                ("切换表情 · " + AiExpressionName(aiExpression), ShowAiFaces),
                ("切换动作 · " + AiMotionName(aiMotion), ShowAiMotions),
                ("切换衣服", ShowAiClothes),
                ("日志信息", () => aiPanel.ShowLog(() => aiDiagnostics?.Text ?? "暂无日志", ShowAiConfiguration))
            };
            aiPanel.ShowOptions("AI 配置", options);
        }
        private bool CanConfigureAi()
        {
            if (aiReady && aiPanel != null && !aiPanel.Busy) return true;
            aiPanel?.SetStatus("请先等待准备完成或停止当前回复"); return false;
        }
        private void ShowAiGirls()
        {
            if (!CanConfigureAi()) return;
            var choices = new List<(string, Action)>();
            for (var i = 0; i < 3; i++)
            {
                var girl = i;
                choices.Add((new[] { "爱花", "凛子", "宁宁" }[girl] + (girl == aiGirl ? " · 当前" : ""), () => {
                    if (girl == aiGirl || !CanConfigureAi()) return;
                    CancelAiTurn(); aiGirl = girl; _ = PrepareAiGirlAsync(++aiGeneration);
                }));
            }
            aiPanel.ShowOptions("切换女友 · 开始新对话", choices, ShowAiConfiguration);
        }
        private void ShowAiFaces() => ShowAiPerformanceChoices(true);
        private void ShowAiMotions() => ShowAiPerformanceChoices(false);

        private void ShowAiPerformanceChoices(bool face)
        {
            if (!CanConfigureAi()) return;
            var count = face ? LovePlusAiPerformanceCatalog.FaceCount : LovePlusAiPerformanceCatalog.MotionCount;
            var first = face ? new uint[] { 0, 1, 10 } : new[] { LovePlusAiPerformanceCatalog.Idle, LovePlusAiPerformanceCatalog.Stand };
            var order = first.Concat(Enumerable.Range(0, count).Select(index => (uint)index)).Distinct().ToArray();
            IReadOnlyList<(string label, Action select)> Search(string query)
            {
                var results = new List<(string, Action)>();
                foreach (var selector in order)
                {
                    var choice = face ? aiPerformance.Face(aiGirl, selector) : aiPerformance.Motion(aiGirl, selector);
                    var id = face ? LovePlusAiPerformanceCatalog.FaceId(selector) : LovePlusAiPerformanceCatalog.MotionId(selector);
                    var label = face ? choice.label :
                        selector == LovePlusAiPerformanceCatalog.Idle ? "会话待机" :
                        selector == LovePlusAiPerformanceCatalog.Stand ? "站立待机" : choice.label;
                    if (query.Length > 0 && !choice.Matches(query) && !label.Contains(query) &&
                        !id.EndsWith("_" + query.PadLeft(face ? 3 : 4, '0'), StringComparison.Ordinal) && id != query)
                        continue;
                    var heading = selector.ToString(face ? "D2" : "D4") + " · " + label;
                    results.Add((heading, () =>
                    {
                        if (!CanConfigureAi()) return;
                        var token = face ? id : selector == LovePlusAiPerformanceCatalog.Idle ? "idle" :
                            selector == LovePlusAiPerformanceCatalog.Stand ? "stand" : id;
                        if (face ? SetAiExpression(token, "手动配置", 3) : PlayAiMotion(token, true))
                            aiPanel.Append("系统", "（" + heading + "）");
                        else aiPanel.SetStatus("当前外观缺少这项表现资源");
                    }));
                }
                return results;
            }
            aiPanel.ShowOptions((face ? "切换表情" : "切换动作") + " · " + count,
                Search(string.Empty), ShowAiConfiguration, lookup: Search);
        }
        private List<uint> AiAvailableClothes()
        {
            var axis = LovePlusCharacterAxes.PresentationAxisFromStoryGirl((uint)aiGirl);
            return fashionDatabase.characters.First(value => value.character_axis == axis).records
                .Where(value => value.family == "cloth" && value.variant == 0 && value.selector >= 0)
                .Select(value => (uint)value.selector).Distinct().OrderBy(value => value)
                .Where(value => scenarioFashionSession.CanLoadCloth(value, 0, aiGirl)).ToList();
        }
        private void ShowAiClothes()
        {
            if (!CanConfigureAi()) return;
            var choices = new List<(string, Action)> { ("恢复进入房间时的搭配", () => _ = ChangeAiClothAsync(null)) };
            var available = AiAvailableClothes();
            for (var i = 0; i < available.Count; i++)
            {
                var selector = available[i];
                choices.Add(("衣服 " + (i + 1).ToString("D3"), () => _ = ChangeAiClothAsync(selector)));
            }
            aiDiagnostics?.Add("可用衣服", new { girl = aiGirl, count = available.Count, selectors = available });
            aiPanel.ShowOptions("切换衣服 · " + available.Count + " 套", choices, ShowAiConfiguration);
        }
        private async Task ChangeAiClothAsync(uint? selector)
        {
            if (!CanConfigureAi()) return;
            var generation = ++aiGeneration;
            aiReady = false; aiPanel.SetReady(false); aiPanel.SetStatus("正在换衣服……");
            aiDiagnostics?.Add("换衣服开始", new { girl = aiGirl, selector, variant = 0 });
            try
            {
                if (selector.HasValue) await scenarioFashionSession.ApplyClothAsync(selector.Value, 0);
                else
                {
                    await scenarioFashionSession.ApplyFashionStateAsync(aiOriginalOutfit);
                    if (IsCurrentAi(generation) && aiOriginalAppearance != null)
                        await scenarioFashionSession.ApplyAppearanceStateAsync(aiOriginalAppearance);
                }
                if (!IsCurrentAi(generation)) return;
                PlayAiMotion(aiMotion, true); scenarioFashionSession.SetVisible(true);
                var deadline = Time.realtimeSinceStartupAsDouble + 30;
                while (IsCurrentAi(generation) && (scenarioFashionSession.IsAppearanceLoading || scenarioFashionSession.IsMotionStartPending || !scenarioFashionSession.HasVisiblePublishedAppearance))
                {
                    if (Time.realtimeSinceStartupAsDouble > deadline) throw new InvalidOperationException("换装等待超时");
                    await Task.Yield();
                }
                if (!IsCurrentAi(generation)) return;
                if (selector.HasValue && scenarioFashionSession.CurrentVariantId != $"fsp:{new[] { "manaka", "rinko", "nene" }[aiGirl]}:0x{selector.Value:x}:v0")
                    throw new InvalidOperationException("衣服没有成功发布");
                if (aiFace.HasValue) ApplyAiFace();
                aiDiagnostics?.Add("换衣服完成", new { variant = scenarioFashionSession.CurrentVariantId, status = scenarioFashionSession.Status });
                aiPanel.Append("系统", "（已换衣服）"); aiPanel.SetStatus(AiReadyStatus);
            }
            catch (Exception error)
            {
                if (!IsCurrentAi(generation)) return;
                aiDiagnostics?.Add("换衣服失败", new { error = error.GetType().Name, status = scenarioFashionSession.Status });
                aiPanel.SetStatus("换衣服失败，可恢复原搭配或切换女友");
            }
            finally { if (IsCurrentAi(generation)) { aiReady = true; aiPanel.SetReady(true); } }
        }
        private bool PlayAiMotion(string motion, bool force = false)
        {
            if (!LovePlusAiPerformanceCatalog.TryMotion(motion, out var selector) ||
                !scenarioFashionSession.CanPlayMotion(selector, aiGirl))
            {
                aiDiagnostics?.Add("动作不可用", new { motion });
                return false;
            }
            var transient = selector != LovePlusAiPerformanceCatalog.Idle && selector != LovePlusAiPerformanceCatalog.Stand;
            if (force || transient || aiMotion != motion || scenarioFashionSession.CurrentMotionSelector != selector)
                scenarioFashionSession.PlayMotion(selector, false, new[] { 0u, transient ? 240u : 350u, selector });
            aiMotion = motion;
            cameraPresentation.SetAiActionFraming(transient && !LovePlusAiPerformanceCatalog.IsConversationMotion(selector));
            aiMotionDuration = transient ? aiPerformance.Motion(aiGirl, selector).seconds : 0;
            aiMotionExpires = 0;
            aiDiagnostics?.Add("动作控制", new { motion, selector, status = scenarioFashionSession.Status });
            return true;
        }

        private void TickAiAction()
        {
            if (!aiReady || aiMotionDuration <= 0 || scenarioFashionSession.IsMotionStartPending ||
                scenarioFashionSession.IsAppearanceLoading) return;
            var now = Time.realtimeSinceStartupAsDouble;
            if (aiMotionExpires == 0) aiMotionExpires = now + aiMotionDuration + .35;
            var owner = scenarioFashionSession.MotionOwner;
            if (owner != null && owner.Kind == 1 && owner.Ended && !owner.Blending)
                owner.ReleasePhase();
            if (now >= aiMotionExpires ||
                (scenarioFashionSession.MotionElapsedSeconds > .15f && scenarioFashionSession.IsMotionComplete))
                PlayAiMotion("idle");
        }

        private bool SetAiExpression(string expression, string source, double holdSeconds = 0)
        {
            if (!LovePlusAiPerformanceCatalog.TryFace(expression, out var selector) ||
                !scenarioFashionSession.CanApplyFace(selector, aiGirl))
            {
                aiDiagnostics?.Add("表情不可用", new { source, expression });
                return false;
            }
            aiExpression = expression;
            aiFace = selector;
            aiFaceExpires = selector != 0 && holdSeconds > 0 ? Time.realtimeSinceStartupAsDouble + holdSeconds : 0;
            ApplyAiFace();
            aiDiagnostics?.Add("表情控制", new { source, expression, selector = aiFace,
                actual = scenarioFashionSession.ActivePresentation?.CurrentFaceSelector,
                status = scenarioFashionSession.Status });
            return true;
        }
        private void ApplyAiFace()
        {
            if (!aiFace.HasValue || !scenarioFashionSession.CanApplyFace(aiFace.Value, aiGirl)) return;
            // Full-strength DEMO expression; the original game's default command strength is 50%.
            scenarioFashionSession.ApplyFace(new LovePlusFaceCommand(aiFace.Value, false, new[] { 100u, 0u, aiFace.Value }));
        }
        private void TickAiFace()
        {
            if (!aiReady) return;
            if (aiFaceExpires > 0 && Time.realtimeSinceStartupAsDouble >= aiFaceExpires)
            {
                aiFaceExpires = 0;
                if (!SetAiExpression("neutral", "表情结束")) aiFace = null;
            }
            var presentation = scenarioFashionSession.ActivePresentation;
            if (aiFace.HasValue && presentation != null && !scenarioFashionSession.IsAppearanceLoading &&
                !scenarioFashionSession.IsMotionStartPending && presentation.CurrentFaceSelector != aiFace.Value)
            {
                var replaced = presentation.CurrentFaceSelector;
                ApplyAiFace();
                if (presentation.CurrentFaceSelector == aiFace.Value)
                    aiDiagnostics?.Add("待机动作后恢复表情", new { replaced, restored = aiFace.Value });
            }
        }
    }
}
