package dev.loveplus.content;

import android.Manifest;
import android.app.Activity;
import android.content.ContentResolver;
import android.content.ContentValues;
import android.content.Intent;
import android.content.pm.PackageManager;
import android.net.Uri;
import android.os.Build;
import android.os.Environment;
import android.provider.MediaStore;
import com.unity3d.player.UnityPlayer;
import java.io.File;
import java.io.FileInputStream;
import java.io.OutputStream;

/** Publishes a photograph in the system gallery, never a private export directory. */
public final class PhotoGallery {
    private PhotoGallery() {}

    public static String export(String sourcePath, String displayName) throws Exception {
        ContentResolver resolver = UnityPlayer.currentActivity.getContentResolver();
        ContentValues values = new ContentValues();
        values.put(MediaStore.Images.Media.DISPLAY_NAME, displayName);
        values.put(MediaStore.Images.Media.MIME_TYPE,
                displayName.toLowerCase(java.util.Locale.ROOT).endsWith(".jpg") ? "image/jpeg" : "image/png");
        if (Build.VERSION.SDK_INT >= 29) {
            values.put(MediaStore.Images.Media.RELATIVE_PATH, Environment.DIRECTORY_PICTURES + "/LovePlus");
            values.put(MediaStore.Images.Media.IS_PENDING, 1);
        } else {
            if (UnityPlayer.currentActivity.checkSelfPermission(Manifest.permission.WRITE_EXTERNAL_STORAGE)
                    != PackageManager.PERMISSION_GRANTED)
                throw new SecurityException("需要允许保存照片的存储权限。");
            File directory = new File(Environment.getExternalStoragePublicDirectory(Environment.DIRECTORY_PICTURES), "LovePlus");
            if (!directory.isDirectory() && !directory.mkdirs()) throw new java.io.IOException("无法创建相册目录。");
            File target = new File(directory, displayName);
            values.put(MediaStore.Images.Media.DATA, target.getAbsolutePath());
        }
        Uri uri = resolver.insert(MediaStore.Images.Media.EXTERNAL_CONTENT_URI, values);
        if (uri == null) throw new java.io.IOException("系统相册无法创建照片。");
        try {
            try (FileInputStream input = new FileInputStream(sourcePath);
                 OutputStream output = resolver.openOutputStream(uri, "w")) {
                if (output == null) throw new java.io.IOException("系统相册无法写入照片。");
                byte[] buffer = new byte[65536];
                int length;
                while ((length = input.read(buffer)) != -1) output.write(buffer, 0, length);
            }
            if (Build.VERSION.SDK_INT >= 29) {
                ContentValues published = new ContentValues();
                published.put(MediaStore.Images.Media.IS_PENDING, 0);
                if (resolver.update(uri, published, null, null) != 1)
                    throw new java.io.IOException("系统相册未能发布照片。");
            }
            return uri.toString();
        } catch (Exception error) {
            resolver.delete(uri, null, null);
            throw error;
        }
    }

    /**
     * Opens a previously exported MediaStore image URI in the device's system
     * photo gallery viewer so the system Back gesture returns straight to the game.
     */
    public static boolean openInGallery(String uriString) {
        if (uriString == null || uriString.isEmpty()) return false;
        Activity activity = UnityPlayer.currentActivity;
        if (activity == null) return false;
        try {
            Uri uri = Uri.parse(uriString);
            Intent intent = new Intent(Intent.ACTION_VIEW);
            intent.setDataAndType(uri, "image/*");
            intent.addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION);
            activity.startActivity(intent);
            return true;
        } catch (Exception ignored) {
            return false;
        }
    }
}
