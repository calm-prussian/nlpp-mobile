package dev.loveplus.content;

import android.app.Activity;
import android.app.Fragment;
import android.app.FragmentManager;
import android.content.Intent;
import android.net.Uri;
import android.os.Bundle;
import com.unity3d.player.UnityPlayer;
import java.io.File;
import java.io.FileInputStream;
import java.io.FileOutputStream;
import java.io.IOException;
import java.io.InputStream;
import java.io.OutputStream;

/** Local Storage Access Framework bridge for exporting and reading local save ZIPs. */
public final class LocalSavePicker extends Fragment {
    private static final int REQUEST_EXPORT = 836;
    private static final String TAG = "LocalSavePicker";

    public static void exportZip(final String receiver, final String localPath, final String exportName) {
        exportFile(receiver, localPath, exportName, "application/zip");
    }

    public static void exportFile(final String receiver, final String localPath, final String exportName, final String mimeType) {
        final Activity activity = UnityPlayer.currentActivity;
        if (activity == null) {
            if (receiver != null) UnityPlayer.UnitySendMessage(receiver, "OnSaveExportError", "无法获取当前界面。");
            return;
        }
        final String resolvedMime = (mimeType != null && !mimeType.isEmpty()) ? mimeType : "application/octet-stream";
        activity.runOnUiThread(() -> {
            try {
                FragmentManager fm = activity.getFragmentManager();
                Fragment existing = fm.findFragmentByTag(TAG);
                if (existing != null) {
                    fm.beginTransaction().remove(existing).commitAllowingStateLoss();
                    fm.executePendingTransactions();
                }
                LocalSavePicker picker = new LocalSavePicker();
                Bundle args = new Bundle();
                args.putString("receiver", receiver);
                args.putString("path", localPath);
                picker.setArguments(args);
                fm.beginTransaction().add(picker, TAG).commit();
                fm.executePendingTransactions();

                Intent intent = new Intent(Intent.ACTION_CREATE_DOCUMENT);
                intent.addCategory(Intent.CATEGORY_OPENABLE);
                intent.setType(resolvedMime);
                if (exportName != null && !exportName.isEmpty()) {
                    intent.putExtra(Intent.EXTRA_TITLE, exportName);
                }
                picker.startActivityForResult(intent, REQUEST_EXPORT);
            } catch (Exception error) {
                if (receiver != null) {
                    UnityPlayer.UnitySendMessage(receiver, "OnSaveExportError", "无法打开系统文件保存器。");
                }
            }
        });
    }

    @Override public void onActivityResult(int request, int result, Intent data) {
        if (request != REQUEST_EXPORT) return;
        final Activity activity = getActivity();
        final Bundle args = getArguments();
        final String receiver = args != null ? args.getString("receiver") : null;
        final String path = args != null ? args.getString("path") : null;
        if (activity != null) {
            activity.getFragmentManager().beginTransaction().remove(this).commitAllowingStateLoss();
        }
        if (receiver == null || activity == null) return;
        if (result != Activity.RESULT_OK || data == null || data.getData() == null) {
            UnityPlayer.UnitySendMessage(receiver, "OnSaveExported", "");
            return;
        }
        final Uri uri = data.getData();
        if (!"content".equals(uri.getScheme())) {
            UnityPlayer.UnitySendMessage(receiver, "OnSaveExportError", "不支持的目标保存位置。");
            return;
        }
        if (path == null) {
            UnityPlayer.UnitySendMessage(receiver, "OnSaveExportError", "待导出的临时存档包不存在。");
            return;
        }
        final File local = new File(path);
        new Thread(() -> {
            try {
                OutputStream rawOut;
                try {
                    rawOut = activity.getContentResolver().openOutputStream(uri, "wt");
                } catch (IllegalArgumentException | UnsupportedOperationException fallbackMode) {
                    rawOut = activity.getContentResolver().openOutputStream(uri);
                }
                if (rawOut == null) throw new IOException("Cannot open destination stream");
                try (InputStream in = new FileInputStream(local);
                     OutputStream out = rawOut) {
                    byte[] buffer = new byte[65536];
                    long total = 0;
                    int count;
                    while ((count = in.read(buffer)) != -1) {
                        total += count;
                        if (total > 1056L * 1024 * 1024) throw new IOException("Archive exceeds size limit");
                        out.write(buffer, 0, count);
                    }
                    out.flush();
                }
                UnityPlayer.UnitySendMessage(receiver, "OnSaveExported", "ok");
            } catch (Exception error) {
                UnityPlayer.UnitySendMessage(receiver, "OnSaveExportError", "写入导出文件失败，请检查剩余空间与存储权限。");
            }
        }, "LovePlusLocalSaveExport").start();
    }
}
