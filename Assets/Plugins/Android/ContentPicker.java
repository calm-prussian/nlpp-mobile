package dev.loveplus.content;

import android.app.Activity;
import android.app.Fragment;
import android.content.Intent;
import android.database.Cursor;
import android.graphics.Bitmap;
import android.graphics.BitmapFactory;
import android.graphics.ImageDecoder;
import android.net.Uri;
import android.os.Build;
import android.provider.OpenableColumns;
import com.unity3d.player.UnityPlayer;
import java.io.File;
import java.io.FileOutputStream;
import java.io.InputStream;
import java.util.Locale;

/** SAF may return a non-seekable stream. Copy to bounded local storage for ZIP64 / photo import. */
public class ContentPicker extends Fragment {
    private static volatile boolean cancelled;
    private String receiver;
    private String cachePath;
    private boolean saveArchive;
    private boolean patchArchive;
    private boolean modelBinary;
    private boolean imageFile;
    private boolean datePackage;
    public static void cancel() { cancelled = true; }
    public static void choose(final String receiver, final String cachePath) {
        chooseFile(receiver, cachePath, false, false, false, false, false);
    }
    public static void chooseSave(final String receiver, final String cachePath) {
        chooseFile(receiver, cachePath, true, false, false, false, false);
    }
    public static void choosePatch(final String receiver, final String cachePath) {
        chooseFile(receiver, cachePath, false, true, false, false, false);
    }
    public static void chooseModel(final String receiver, final String cachePath) {
        chooseFile(receiver, cachePath, false, false, true, false, false);
    }
    public static void chooseImage(final String receiver, final String cachePath) {
        chooseFile(receiver, cachePath, false, false, false, true, false);
    }
    public static void chooseDatePackage(final String receiver, final String cachePath) {
        chooseFile(receiver, cachePath, false, false, false, false, true);
    }
    private static void chooseFile(final String receiver, final String cachePath, final boolean saveArchive, final boolean patchArchive, final boolean modelBinary, final boolean imageFile, final boolean datePackage) {
        cancelled = false;
        final Activity activity = UnityPlayer.currentActivity;
        if (activity == null) {
            if (receiver != null) UnityPlayer.UnitySendMessage(receiver, "OnPackError", "无法获取当前界面。");
            return;
        }
        activity.runOnUiThread(() -> {
            ContentPicker fragment = new ContentPicker();
            fragment.receiver = receiver;
            fragment.cachePath = cachePath;
            fragment.saveArchive = saveArchive;
            fragment.patchArchive = patchArchive;
            fragment.modelBinary = modelBinary;
            fragment.imageFile = imageFile;
            fragment.datePackage = datePackage;
            activity.getFragmentManager().beginTransaction().add(fragment, "LovePlusContentPicker").commit();
            activity.getFragmentManager().executePendingTransactions();
            Intent intent = new Intent(Intent.ACTION_OPEN_DOCUMENT);
            intent.addCategory(Intent.CATEGORY_OPENABLE);
            intent.setType(imageFile ? "image/*" : "*/*");
            if (!imageFile) {
                intent.putExtra(Intent.EXTRA_LOCAL_ONLY, true);
            }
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
        final boolean isImage = imageFile;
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
                if (isImage) {
                    destination = decodeAndNormalizeImage(activity, uri, directory);
                    UnityPlayer.UnitySendMessage(target, "OnPackSelected", destination.getAbsolutePath());
                    return;
                }
                if (patchArchive) {
                    destination = createPatchDestinationFile(activity, uri, directory);
                } else {
                    String suffix = datePackage ? ".lpdate" : (modelBinary ? ".bin" : (saveArchive ? ".zip" : ".lpk"));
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
                        if (datePackage && copied + length > 256L * 1024 * 1024)
                            throw new java.io.IOException("约会路线文件超过 256 MB，请确认选择的是有效的 .lpdate 文件。");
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

    private static File decodeAndNormalizeImage(Activity activity, Uri uri, File directory) throws java.io.IOException {
        final int maxEdge = 1024;
        Bitmap decoded = null;
        try {
            if (Build.VERSION.SDK_INT >= 28) {
                ImageDecoder.Source source = ImageDecoder.createSource(activity.getContentResolver(), uri);
                decoded = ImageDecoder.decodeBitmap(source, (decoder, info, src) -> {
                    decoder.setAllocator(ImageDecoder.ALLOCATOR_SOFTWARE);
                    int w = info.getSize().getWidth();
                    int h = info.getSize().getHeight();
                    int edge = Math.max(w, h);
                    if (edge > maxEdge && edge > 0) {
                        float scale = (float) maxEdge / (float) edge;
                        int tw = Math.max(1, Math.round(w * scale));
                        int th = Math.max(1, Math.round(h * scale));
                        decoder.setTargetSize(tw, th);
                    }
                });
            } else {
                BitmapFactory.Options bounds = new BitmapFactory.Options();
                bounds.inJustDecodeBounds = true;
                try (InputStream probe = activity.getContentResolver().openInputStream(uri)) {
                    if (probe == null) throw new java.io.IOException("无法读取所选照片。");
                    BitmapFactory.decodeStream(probe, null, bounds);
                }
                int sample = 1;
                int edge = Math.max(bounds.outWidth, bounds.outHeight);
                while (edge / sample > maxEdge * 2) sample *= 2;
                BitmapFactory.Options opts = new BitmapFactory.Options();
                opts.inSampleSize = sample;
                try (InputStream stream = activity.getContentResolver().openInputStream(uri)) {
                    if (stream == null) throw new java.io.IOException("无法读取所选照片。");
                    decoded = BitmapFactory.decodeStream(stream, null, opts);
                }
                if (decoded != null) {
                    int w = decoded.getWidth();
                    int h = decoded.getHeight();
                    int curEdge = Math.max(w, h);
                    if (curEdge > maxEdge && curEdge > 0) {
                        float scale = (float) maxEdge / (float) curEdge;
                        Bitmap scaled = Bitmap.createScaledBitmap(
                            decoded,
                            Math.max(1, Math.round(w * scale)),
                            Math.max(1, Math.round(h * scale)),
                            true);
                        if (scaled != decoded) {
                            decoded.recycle();
                            decoded = scaled;
                        }
                    }
                }
            }
            if (decoded == null) {
                throw new java.io.IOException("无法解码所选图片，请选择 JPG 或 PNG 照片。");
            }
            File destination = File.createTempFile("selected-photo-", ".jpg", directory);
            try (FileOutputStream out = new FileOutputStream(destination)) {
                if (!decoded.compress(Bitmap.CompressFormat.JPEG, 88, out)) {
                    destination.delete();
                    throw new java.io.IOException("无法保存处理后的照片。");
                }
                out.flush();
            }
            return destination;
        } finally {
            if (decoded != null && !decoded.isRecycled()) {
                decoded.recycle();
            }
        }
    }
}
