package dev.loveplus.content;

import android.app.Activity;
import android.app.AlertDialog;
import android.app.Fragment;
import android.content.Intent;
import android.net.Uri;
import android.os.Bundle;
import android.widget.Toast;
import com.unity3d.player.UnityPlayer;
import java.io.*;
import java.util.concurrent.atomic.AtomicReference;

/** Local Storage Access Framework bridge. Never requests broad storage permissions. */
public final class LocalSavePicker extends Fragment {
    private static final AtomicReference<String> reply = new AtomicReference<>();
    private static final int PICK = 836;
    public static String take() { return reply.getAndSet(null); }

    public static void notice(String message) {
        Activity a = UnityPlayer.currentActivity;
        a.runOnUiThread(() -> Toast.makeText(a, message, Toast.LENGTH_LONG).show());
    }

    public static void menu(boolean previous) {
        reply.set(null);
        Activity a = UnityPlayer.currentActivity;
        a.runOnUiThread(() -> new AlertDialog.Builder(a)
            .setTitle("本地存档 · 全部槽位和相册")
            .setItems(previous ? new String[]{"导出到本机 ZIP", "从本机 ZIP 导入", "恢复上次导入前的存档"}
                               : new String[]{"导出到本机 ZIP", "从本机 ZIP 导入"},
                (d, i) -> reply.set(new String[]{"export","import","rollback"}[i]))
            .setNegativeButton("取消", (d,i) -> reply.set("cancel"))
            .setOnCancelListener(d -> reply.set("cancel")).show());
    }

    public static void exportOptions() {
        reply.set(null);
        Activity a = UnityPlayer.currentActivity;
        a.runOnUiThread(() -> new AlertDialog.Builder(a)
            .setTitle("选择本地备份类型")
            .setItems(new String[]{"完整备份（含小游戏和成长数据）", "标准备份（不含小游戏和成长数据）"},
                (d, i) -> reply.set(i == 0 ? "full" : "standard"))
            .setNegativeButton("取消", (d,i) -> reply.set("cancel"))
            .setOnCancelListener(d -> reply.set("cancel")).show());
    }

    public static void confirm(String slots) {
        reply.set(null);
        Activity a = UnityPlayer.currentActivity;
        a.runOnUiThread(() -> new AlertDialog.Builder(a)
            .setTitle("替换本机全部存档？")
            .setMessage("已校验的槽位  " + slots + "\n\n将整体替换全部六个槽位、相册和共用数据，不会自动合并。备份中没有的槽位会清空。保留最近一次导入前的副本。\n\n确认后游戏将退出，下次启动时生效。")
            .setNegativeButton("取消", (d,i) -> reply.set("cancel"))
            .setPositiveButton("替换并退出", (d,i) -> reply.set("yes"))
            .setOnCancelListener(d -> reply.set("cancel")).show());
    }

    public static void pick(String path, String exportName) {
        reply.set(null);
        Activity a = UnityPlayer.currentActivity;
        a.runOnUiThread(() -> {
            try {
                LocalSavePicker picker = new LocalSavePicker();
                Bundle args = new Bundle();
                args.putString("path", path);
                args.putBoolean("write", !exportName.isEmpty());
                picker.setArguments(args);
                a.getFragmentManager().beginTransaction().add(picker, "LocalSavePicker").commit();
                a.getFragmentManager().executePendingTransactions();
                Intent intent = new Intent(exportName.isEmpty() ? Intent.ACTION_OPEN_DOCUMENT : Intent.ACTION_CREATE_DOCUMENT);
                intent.addCategory(Intent.CATEGORY_OPENABLE);
                intent.setType(exportName.isEmpty() ? "*/*" : "application/zip");
                intent.putExtra(Intent.EXTRA_LOCAL_ONLY, true);
                if (!exportName.isEmpty()) intent.putExtra(Intent.EXTRA_TITLE, exportName);
                picker.startActivityForResult(intent, PICK);
            } catch (Exception e) { reply.set("error"); }
        });
    }

    @Override public void onActivityResult(int request, int result, Intent data) {
        if (request != PICK) return;
        Activity a = getActivity();
        getFragmentManager().beginTransaction().remove(this).commitAllowingStateLoss();
        if (result != Activity.RESULT_OK || data == null || data.getData() == null) {
            reply.set("cancel");
            return;
        }
        Uri uri = data.getData();
        if (!"content".equals(uri.getScheme())) { reply.set("error"); return; }
        boolean write = getArguments().getBoolean("write");
        File local = new File(getArguments().getString("path"));
        new Thread(() -> {
            try {
                try (InputStream in = write ? new FileInputStream(local) : a.getContentResolver().openInputStream(uri);
                     OutputStream out = write ? a.getContentResolver().openOutputStream(uri,"wt") : new FileOutputStream(local)) {
                    byte[] buffer = new byte[65536];
                    long total = 0;
                    int count;
                    while ((count = in.read(buffer)) != -1) {
                        total += count;
                        if (total > 1056L * 1024 * 1024) throw new IOException();
                        out.write(buffer,0,count);
                    }
                    out.flush();
                }
                reply.set("ok");
            } catch (Exception e) { reply.set("error"); }
        }, "LocalSaveTransfer").start();
    }
}
