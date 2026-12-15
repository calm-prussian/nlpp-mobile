package dev.loveplus.content;

import android.app.AlertDialog;
import android.content.SharedPreferences;
import android.widget.Toast;
import com.unity3d.player.UnityPlayerActivity;

public final class GraphicsActivity extends UnityPlayerActivity {
    private static final String[] LABELS = {"自动（Unity 默认）", "Vulkan", "OpenGL ES 3"};
    private SharedPreferences prefs;

    @Override protected String updateUnityCommandLineArguments(String args) {
        prefs = getSharedPreferences("graphics_backend", MODE_PRIVATE);
        int choice = prefs.getInt("choice", 0);
        // A forced backend that failed before the first frames must not lock out the user.
        if (prefs.getBoolean("starting", false) || choice < 0 || choice >= LABELS.length) {
            prefs.edit().clear().commit();
            choice = 0;
        }
        String base = args == null ? "" : args.replaceAll(
            "(?i)(?<!\\S)-force-(?:vulkan|gles(?:20|30|31aep|31|32)?)(?!\\S)", "").trim();
        if (choice == 0 || !prefs.edit().putBoolean("starting", true).commit()) return base;
        return (base + (choice == 1 ? " -force-vulkan" : " -force-gles30")).trim();
    }

    public void graphicsReady() {
        if (prefs.getBoolean("starting", false)) prefs.edit().remove("starting").apply();
    }

    public void resetGraphicsBackend() {
        if (prefs.getInt("choice", 0) == 0) return;
        prefs.edit().clear().apply();
        runOnUiThread(() -> Toast.makeText(this, "下次启动自动选择图形接口", Toast.LENGTH_LONG).show());
    }

    public void selectGraphicsBackend(String actual) {
        runOnUiThread(() -> {
            if (isFinishing() || isDestroyed()) return;
            final int[] selected = {prefs.getInt("choice", 0)};
            new AlertDialog.Builder(this)
                .setTitle("图形接口 · 当前 " + actual + "\n保存后完全退出游戏，重新打开生效")
                .setSingleChoiceItems(LABELS, selected[0], (dialog, index) -> selected[0] = index)
                .setNegativeButton("取消", null)
                .setPositiveButton("保存", (dialog, which) -> {
                    boolean ok = prefs.edit().putInt("choice", selected[0]).remove("starting").commit();
                    Toast.makeText(this, ok ? "下次启动使用：" + LABELS[selected[0]] : "保存失败，请重试",
                        Toast.LENGTH_LONG).show();
                }).show();
        });
    }
}
