package dev.loveplus.content;

import android.app.Activity;
import android.app.Fragment;
import android.content.Intent;
import android.database.Cursor;
import android.net.Uri;
import android.provider.OpenableColumns;
import com.unity3d.player.UnityPlayer;
import java.io.File;
import java.io.FileOutputStream;
import java.io.InputStream;
import java.util.Locale;

/** SAF may return a non-seekable stream. Copy to bounded local storage for ZIP64 import. */
public class ContentPicker extends Fragment {
    private static volatile boolean cancelled;
    private String receiver;
    private String cachePath;
    private boolean saveArchive;
    private boolean patchArchive;
    private boolean modelBinary;
    public static void cancel() { cancelled = true; }
    public static void choose(final String receiver, final String cachePath) {
        chooseFile(receiver, cachePath, false, false, false);
    }
    public static void chooseSave(final String receiver, final String cachePath) {
        chooseFile(receiver, cachePath, true, false, false);
    }
    public static void choosePatch(final String receiver, final String cachePath) {
        chooseFile(receiver, cachePath, false, true, false);
    }
    public static void chooseModel(final String receiver, final String cachePath) {
        chooseFile(receiver, cachePath, false, false, true);
    }
    private static void chooseFile(final String receiver, final String cachePath, final boolean saveArchive, final boolean patchArchive, final boolean modelBinary) {
        cancelled = false;
        final Activity activity = UnityPlayer.currentActivity;
        activity.runOnUiThread(() -> {
            ContentPicker fragment = new ContentPicker();
            fragment.receiver = receiver;
            fragment.cachePath = cachePath;
            fragment.saveArchive = saveArchive;
            fragment.patchArchive = patchArchive;
            fragment.modelBinary = modelBinary;
            activity.getFragmentManager().beginTransaction().add(fragment, "LovePlusContentPicker").commit();
            activity.getFragmentManager().executePendingTransactions();
            Intent intent = new Intent(Intent.ACTION_OPEN_DOCUMENT);
            intent.addCategory(Intent.CATEGORY_OPENABLE);
            intent.setType("*/*");
            intent.putExtra(Intent.EXTRA_LOCAL_ONLY, true);
            try { fragment.startActivityForResult(intent, 812); }
            catch (Exception error) {
                activity.getFragmentManager().beginTransaction().remove(fragment).commitAllowingStateLoss();
                UnityPlayer.UnitySendMessage(receiver, "OnPackError", error.toString());
            }
        });
    }

    @Override public void onActivityResult(int request, int result, Intent data) {
        if (request != 812) return;
        final Activity activity = getActivity();
        final String target = receiver;
        final String selectedCache = cachePath;
        if (target == null || activity == null) return;
        if (result != Activity.RESULT_OK || data == null || data.getData() == null) {
            UnityPlayer.UnitySendMessage(target, "OnPackSelected", "");
            activity.getFragmentManager().beginTransaction().remove(this).commitAllowingStateLoss();
            return;
        }
        final Uri uri = data.getData();
        activity.getFragmentManager().beginTransaction().remove(this).commitAllowingStateLoss();
        new Thread(() -> {
            File destination = null;
            try {
                File directory = new File(selectedCache);
                if (!directory.exists() && !directory.mkdirs()) throw new java.io.IOException("Cannot create import cache");
                if (patchArchive) {
                    destination = createPatchDestinationFile(activity, uri, directory);
                } else {
                    String suffix = modelBinary ? ".bin" : (saveArchive ? ".zip" : ".lpk");
                    destination = File.createTempFile("selected-", suffix, directory);
                }
                long copied = 0, lastReport = 0;
                byte[] buffer = new byte[1024 * 1024];
                try (InputStream input = activity.getContentResolver().openInputStream(uri);
                     FileOutputStream output = new FileOutputStream(destination)) {
                    if (input == null) throw new java.io.IOException("Cannot open local file");
                    int length;
                    while ((length = input.read(buffer)) != -1) {
                        if (cancelled) throw new java.io.IOException("Import cancelled");
                        if (saveArchive && copied + length > 1024L * 1024 * 1024)
                            throw new java.io.IOException("存档 ZIP 超过 1 GB，请仅打包该游戏的主档和 ExtData。");
                        if (modelBinary && copied + length > 512L * 1024 * 1024)
                            throw new java.io.IOException("语音模型文件超过 512 MB，请选择 ggml-tiny 或 ggml-base .bin 模型。");
                        if (directory.getUsableSpace() < length + 64L * 1024 * 1024)
                            throw new java.io.IOException("Not enough free space to read pack");
                        output.write(buffer, 0, length);
                        copied += length;
                        long now = System.currentTimeMillis();
                        if (now - lastReport > 500) {
                            UnityPlayer.UnitySendMessage(target, "OnPackCopyProgress", Long.toString(copied / 1048576));
                            lastReport = now;
                        }
                    }
                }
                UnityPlayer.UnitySendMessage(target, "OnPackSelected", destination.getAbsolutePath());
            } catch (Exception error) {
                if (destination != null) destination.delete();
                UnityPlayer.UnitySendMessage(target, "OnPackError", error.toString());
            }
        }, "LovePlusContentImport").start();
    }

    private static File createPatchDestinationFile(Activity activity, Uri uri, File directory) throws java.io.IOException {
        String displayName = null;
        try (Cursor cursor = activity.getContentResolver().query(uri, new String[] { OpenableColumns.DISPLAY_NAME }, null, null, null)) {
            if (cursor != null && cursor.moveToFirst()) {
                displayName = cursor.getString(0);
            }
        } catch (Exception ignored) { }
        if (displayName == null || displayName.trim().isEmpty()) {
            displayName = uri.getLastPathSegment();
        }
        String suffix = ".zip";
        String safeBase = "";
        if (displayName != null) {
            String baseName = new File(displayName.trim()).getName();
            String lower = baseName.toLowerCase(Locale.ROOT);
            if (lower.endsWith(".lpk")) {
                suffix = ".lpk";
                baseName = baseName.substring(0, baseName.length() - 4);
            } else if (lower.endsWith(".lpcontent")) {
                suffix = ".lpcontent";
                baseName = baseName.substring(0, baseName.length() - 10);
            } else if (lower.endsWith(".zip")) {
                suffix = ".zip";
                baseName = baseName.substring(0, baseName.length() - 4);
            }
            safeBase = baseName.replaceAll("[^A-Za-z0-9._\\-\\u4e00-\\u9fa5]", "_").trim();
            if (safeBase.startsWith(".")) safeBase = "_" + safeBase;
            if (safeBase.length() > 80) safeBase = safeBase.substring(0, 80);
        }
        if (!safeBase.isEmpty()) {
            File named = new File(directory, safeBase + suffix);
            if (named.exists()) named.delete();
            if (named.createNewFile()) return named;
        }
        return File.createTempFile("selected-patch-", suffix, directory);
    }
}
