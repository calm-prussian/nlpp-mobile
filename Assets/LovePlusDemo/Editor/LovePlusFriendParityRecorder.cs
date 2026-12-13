// Temporary, read-only recorder for the paired natural-play QA session.
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Collections.Generic;
using Newtonsoft.Json;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using LovePlus.Scenario;

[InitializeOnLoad]
public static class LovePlusFriendParityRecorder
{
    static readonly string Root = Path.Combine(Directory.GetCurrentDirectory(), "build/qa-nene-parity-20261111");
    static readonly HashSet<ScenarioRuntime> Seen = new HashSet<ScenarioRuntime>();
    static double next;
    static string lastUi;
    static int sequence;
    static Vector3 lastMouse;
    static LovePlusFriendParityRecorder() { EditorApplication.update += Tick; }
    public static void Record(string kind, object value) => File.AppendAllText(Path.Combine(Root, "unity-observations.jsonl"),
        JsonConvert.SerializeObject(new { at = DateTimeOffset.Now, frame = Time.frameCount, kind, value }) + "\n");
    static void Tick()
    {
        if (!EditorApplication.isPlaying || !Directory.Exists(Root) ||
            Environment.GetEnvironmentVariable("LOVEPLUS_DEMO_SAVE_ROOT") != Path.Combine(Root, "unity-saves")) return;
        var observerHost = UnityEngine.Object.FindObjectOfType<ScenarioRuntimeDriver>();
        var bootstrap = UnityEngine.Object.FindObjectsOfType<MonoBehaviour>().FirstOrDefault(x => x.GetType().Name == "LovePlusDemoBootstrap");
        if (bootstrap != null && bootstrap.GetComponent<LovePlusParityInputObserver>() == null)
            bootstrap.gameObject.AddComponent<LovePlusParityInputObserver>();
        foreach (var driver in UnityEngine.Object.FindObjectsOfType<ScenarioRuntimeDriver>())
        {
            var runtime = driver.Runtime;
            if (runtime == null || !Seen.Add(runtime)) continue;
            Record("runtime-observed", runtime.Status.ToString());
            runtime.NativeCommandExecuted += (context, result) => Record("native", new {
                operation = context.Operation, arguments = context.Arguments,
                result = result.ReturnValue, ticket = result.Ticket });
            runtime.ScriptCallStarted += (operation, target) => Record("script-call", new { operation, target });
            runtime.ScriptCallReturned += (target, result) => Record("script-return", new { target, result });
            runtime.ExecutionResumed += (ticket, result) => Record("input-resumed", new { ticket, result });
            runtime.ExecutionCompleted += (result, steps) => Record("completed", new { result, steps });
            runtime.ExecutionFaulted += error => Record("faulted", error.ToString());
        }
        if (EditorApplication.timeSinceStartup < next) return;
        next = EditorApplication.timeSinceStartup + 0.5;
        var ui = string.Join("\n", UnityEngine.Object.FindObjectsOfType<Text>()
            .Where(text => text.isActiveAndEnabled && !string.IsNullOrWhiteSpace(text.text))
            .Select(text => text.name + ": " + text.text).OrderBy(value => value));
        var mouse = Input.mousePosition;
        if (mouse != lastMouse) {
            lastMouse = mouse;
            var hits = new List<UnityEngine.EventSystems.RaycastResult>();
            var es = UnityEngine.EventSystems.EventSystem.current;
            if (es != null) es.RaycastAll(new UnityEngine.EventSystems.PointerEventData(es) { position = mouse }, hits);
            Record("pointer-observed", new { mouse = mouse.ToString(), width = Screen.width, height = Screen.height,
                hits = hits.Take(5).Select(hit => hit.gameObject.name).ToArray(),
                selected = es?.currentSelectedGameObject?.name });
        }
        if (ui == lastUi) return;
        lastUi = ui;
        Record("visible-text", ui);
        var host = UnityEngine.Object.FindObjectsOfType<MonoBehaviour>()
            .FirstOrDefault(item => item.GetType().Name == "LovePlusDemoBootstrap");
        if (host == null) return;
        var capture = host.GetType().GetMethod("CaptureFriendModeDebugSnapshot", BindingFlags.NonPublic | BindingFlags.Instance,
            null, Type.EmptyTypes, null);
        if (capture == null) return;
        try {
            var snapshot = capture.Invoke(host, null);
            if (snapshot == null) return;
            var json = JsonConvert.SerializeObject(snapshot, Formatting.Indented);
            File.WriteAllText(Path.Combine(Root, "unity-state-current.json"), json);
            File.WriteAllText(Path.Combine(Root, "unity-state-" + (++sequence).ToString("D5") + ".json"), json);
        } catch (Exception error) { Record("recorder-error", error.ToString()); }
    }
}

public sealed class LovePlusParityInputObserver : MonoBehaviour
{
    Vector3 previous;
    void Update()
    {
        if (Input.mousePosition == previous && !Input.GetMouseButtonDown(0) && !Input.GetMouseButtonUp(0)) return;
        previous = Input.mousePosition;
        var es = UnityEngine.EventSystems.EventSystem.current;
        var hits = new List<UnityEngine.EventSystems.RaycastResult>();
        if(es != null) es.RaycastAll(new UnityEngine.EventSystems.PointerEventData(es) { position = Input.mousePosition }, hits);
        LovePlusFriendParityRecorder.Record("game-pointer", new { mouse = previous.ToString(), Screen.width, Screen.height,
            down = Input.GetMouseButtonDown(0), up = Input.GetMouseButtonUp(0),
            hits = hits.Take(4).Select(hit => hit.gameObject.name).ToArray(), selected = es?.currentSelectedGameObject?.name });
    }
}
