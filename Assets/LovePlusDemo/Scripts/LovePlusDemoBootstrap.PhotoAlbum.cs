using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using LovePlus.Content;
using LovePlus.Scenario;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private readonly List<Texture2D> albumThumbnails = new List<Texture2D>();
        private LovePlusPhotoAlbumFilter albumFilter;
        private int albumPage;
        private GameObject albumOverlay;
        private bool albumExporting;
        private bool albumReturnToInventory;
        private Action albumReturnToHost;
        private Texture2D albumFullscreenTexture;
        private GameObject albumFullscreenRoot, albumActionMenuRoot;
        private LovePlusPhotoDetailsDialog albumDetails;
        private static readonly string[] AlbumFilters = { "所有的照片", "今天的照片", "过去一周的照片", "过去一个月的照片", "最爱的照片", "照片邮件" };

        private static void ReleaseAlbumTexture(Texture2D texture)
        {
            if (Application.isPlaying) Destroy(texture); else DestroyImmediate(texture);
        }
        private void ClearAlbumThumbnails()
        {
            albumExportGeneration++;
            if (albumExportCoroutine != null) { StopCoroutine(albumExportCoroutine); albumExportCoroutine = null; }
            albumExporting = false;
            CloseAlbumDialog();
            foreach (var texture in albumThumbnails) if (texture != null) ReleaseAlbumTexture(texture);
            albumThumbnails.Clear();
            if (albumFullscreenTexture != null) { ReleaseAlbumTexture(albumFullscreenTexture); albumFullscreenTexture = null; }
            if (albumPopup != null) albumPopup.HideImmediately();
            albumOverlay = null; albumPopup = null; albumView = null;
            albumWallpaperPicker = albumWallpaperStandard = false;
        }

        private void ShowLoverPhotoAlbum()
        {
            albumWallpaperPicker = albumWallpaperStandard = false;
            albumReturnToHost = null;
            albumReturnToInventory = loverInventoryRoot != null && loverInventoryRoot.activeInHierarchy;
            albumFilter = LovePlusPhotoAlbumFilter.All;
            ShowLoverPhotoAlbumPage(0);
        }

        private LovePlusPhotoAlbumView albumView;
        private LovePlusMyroomSaveDialog albumPopup;
        private bool albumWallpaperPicker, albumWallpaperStandard;
        private int albumExportGeneration;
        private Coroutine albumExportCoroutine;
        private LovePlusPhotoAlbum ActivePhotoAlbum => PhotoAlbum;

        private void ShowLoverPhotoAlbumPage(int page)
        {
            if (albumView == null)
            {
                var picker = albumWallpaperPicker; var standard = albumWallpaperStandard;
                StopLoverInventoryUi();
                albumWallpaperPicker = picker; albumWallpaperStandard = standard;
                loverInventoryRoot = CreateLoverRoomPage("Photo Album", picker ? "壁纸设置" : "相册");
                albumView = loverInventoryRoot.AddComponent<LovePlusPhotoAlbumView>();
                albumView.Initialize(uiFont, () =>
                    {
                        if (albumExporting || albumView.IsTurning) return;
                        PlayUiSoundEffect(0x0100031au);
                        DeleteAlbumUnfavorited();
                    }, () =>
                    {
                        if (albumExporting || albumView.IsTurning) return;
                        PlayUiSoundEffect(0x0100031au);
                        ConfirmAlbumExport(ActivePhotoAlbum.Read().Where(entry => entry.IsAvailable && entry.Record != null).ToArray());
                    }, () =>
                    {
                        if (albumExporting || albumView.IsTurning) return;
                        PlayUiSoundEffect(0x0100031au);
                        ShowAlbumSearch();
                    }, () =>
                    {
                        if (albumExporting) return;
                        PlayUiSoundEffect(0x0100031bu);
                        if (albumWallpaperPicker) { ShowLoverWallpaperMenu(); return; }
                        if (albumReturnToHost != null)
                        {
                            var returned = albumReturnToHost;
                            albumReturnToHost = null;
                            returned(); return;
                        }
                        if (albumReturnToInventory) ShowLoverInventoryKinds();
                        else ReturnToLoverHome();
                    }, direction =>
                    {
                        if (albumExporting) return;
                        if (!albumWallpaperPicker)
                            PlayUiSoundEffect(direction > 0 ? 0x01000320u : 0x01000321u);
                        RefreshAlbumPage(albumPage + direction, true, direction);
                    }, entry => { if (!albumExporting) ShowAlbumFullscreen(entry); },
                    picker ? null : (Action<LovePlusPhotoAlbumEntry, RectTransform>)((entry, anchor) => { if (!albumExporting) ShowAlbumActions(entry, anchor); }),
                    showBulkActions: !picker, showSearch: !picker || !standard, showMetadata: !picker || !standard,
                    photoPress: !picker || standard ? (Action<Button>)BindRoomSubmenuPressSound : null);
                BindRoomSubmenuPressSound(albumView.DeleteButton);
                BindRoomSubmenuPressSound(albumView.ExportButton);
                BindRoomSubmenuPressSound(albumView.SearchButton);
                BindRoomSubmenuPressSound(albumView.BackButton);
                albumView.LayoutChanged += () => RefreshAlbumPage(albumPage);
            }
            RefreshAlbumPage(page);
        }

        private void RefreshAlbumPage(int page, bool animate = false, int direction = 1)
        {
            if (albumView == null || albumView.IsTurning) return;
            try
            {
                var all = albumWallpaperPicker && albumWallpaperStandard
                    ? (IReadOnlyList<LovePlusPhotoAlbumEntry>)new[] { LovePlusPhotoAlbumEntry.Wallpaper(0), LovePlusPhotoAlbumEntry.Wallpaper(1), LovePlusPhotoAlbumEntry.Wallpaper(2) }
                    : ActivePhotoAlbum.Read();
                var entries = LovePlusPhotoAlbum.Filter(all, albumFilter, LoverLocalNow);
                var caption = albumWallpaperPicker && albumWallpaperStandard ? string.Empty :
                    albumFilter == LovePlusPhotoAlbumFilter.All ? string.Empty : AlbumFilters[(int)albumFilter];
                albumView.Show(entries, page, caption, animate, direction);
                albumPage = albumView.Page;
                albumView.DeleteButton.interactable = !albumExporting && all.Any(entry => entry.Record != null && entry.HasFavoriteState && !entry.Record.favorite);
                albumView.ExportButton.interactable = !albumExporting && all.Any(entry => entry.Record != null && entry.IsAvailable);
                albumView.SearchButton.interactable = !albumExporting;
            }
            catch (Exception error) { AlbumMessage("相册无法读取：" + error.Message); }
        }

        private void DeleteAlbumUnfavorited()
        {
            if (albumExporting || albumView.IsTurning) return;
            var album = ActivePhotoAlbum;
            AlbumConfirm("删除所有未收藏的照片？\n收藏的照片将保留。\n删除后无法恢复。", () =>
            {
                album.DeleteUnfavorited();
                SyncRoomWallpaperAfterPhotoDeletion();
                RefreshAlbumPage(0);
            });
        }

        private string AlbumPhotoTitle(LovePlusPhotoAlbumEntry entry)
        {
            if (!string.IsNullOrWhiteSpace(entry.Record?.title)) return entry.Record.title;
            return DateTime.TryParse(entry.Record?.taken_at, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var date)
                ? date.ToString("yyyy/MM/dd HH:mm", CultureInfo.InvariantCulture) : "照片";
        }

        private void AddAlbumPhoto(Transform parent, LovePlusPhotoAlbumEntry entry, Vector2 position, Vector2 size, bool fullscreen = false)
        {
            var holder = CreateRectObject("Photo", parent);
            SetRect((RectTransform)holder.transform, position, size);
            var texture = entry.ResourcePath == null ? new Texture2D(2, 2, TextureFormat.RGB24, false) : LovePlusResources.Load<Texture2D>(entry.ResourcePath);
            if (texture == null) throw new IOException("壁纸资源无法读取。");
            if (entry.ResourcePath == null)
            {
                if (fullscreen) albumFullscreenTexture = texture; else albumThumbnails.Add(texture);
                if (!texture.LoadImage(File.ReadAllBytes(entry.ImagePath))) throw new IOException("照片图像无法解码。");
            }
            var image = CreateRectObject("Image", holder.transform);
            Stretch((RectTransform)image.transform);
            var raw = image.AddComponent<RawImage>(); raw.texture = texture; raw.raycastTarget = false;
            var fit = image.AddComponent<AspectRatioFitter>();
            fit.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            fit.aspectRatio = (float)texture.width / texture.height;
        }

        private LovePlusMyroomSaveDialog AlbumPopup()
        {
            if (albumPopup == null)
            {
                albumPopup = loverInventoryRoot.AddComponent<LovePlusMyroomSaveDialog>();
                albumPopup.Initialize(loverInventoryRoot.transform, uiFont, () => false, null, PlayUiSoundEffect);
            }
            return albumPopup;
        }

        private void CloseAlbumDialog()
        {
            var details = albumDetails; albumDetails = null;
            if (details != null) details.DisposeImmediately();
            if (albumFullscreenTexture != null) { ReleaseAlbumTexture(albumFullscreenTexture); albumFullscreenTexture = null; }
            if (albumPopup != null) albumPopup.HideImmediately();
            LovePlusPhotoAlbumView.Remove(albumFullscreenRoot); albumFullscreenRoot = null;
            LovePlusPhotoAlbumView.Remove(albumActionMenuRoot); albumActionMenuRoot = null;
            albumOverlay = null;
        }
        private void AlbumMessage(string message)
        {
            CloseAlbumDialog();
            AlbumPopup().ShowMessage(message);
        }
        private void AlbumConfirm(string message, Action confirmed)
        {
            CloseAlbumDialog();
            AlbumPopup().ShowDecision(message, () =>
            {
                try { confirmed(); }
                catch (Exception error) { RefreshAlbumPage(albumPage); AlbumMessage("删除未完成：" + error.Message); }
            }, warning: true);
        }

        private void ShowAlbumSearch()
        {
            if (albumExporting || albumView.IsTurning) return;
            CloseAlbumDialog();
            AlbumPopup().ShowSelection(AlbumFilters, (int)albumFilter,
                choice => { albumFilter = (LovePlusPhotoAlbumFilter)choice; RefreshAlbumPage(0); },
                choicePressed: choice =>
                {
                    // Native search has five authored touch targets. Photo Mail
                    // is an additional filter for imported personal media.
                    if (choice < 5) PlayUiSoundEffect(0x01000319u);
                });
        }

        private void ShowAlbumFullscreen(LovePlusPhotoAlbumEntry entry)
        {
            try
            {
                CloseAlbumDialog();
                albumFullscreenRoot = CreateRectObject("Album Fullscreen", canvas.transform); Stretch((RectTransform)albumFullscreenRoot.transform);
                albumFullscreenRoot.AddComponent<Image>().color = Color.black;
                AddAlbumPhoto(albumFullscreenRoot.transform, entry, Vector2.zero, ((RectTransform)canvas.transform).rect.size - new Vector2(8, 8), true);
                var safe = CreateRectObject("Fullscreen Safe Controls", albumFullscreenRoot.transform);
                Stretch((RectTransform)safe.transform); safe.AddComponent<LovePlusSafeArea>();
                var close = LovePlusPhotoAlbumView.Rect("Album Fullscreen Close", safe.transform, new Vector2(-7, -5), new Vector2(28, 28));
                close.anchorMin = close.anchorMax = close.pivot = Vector2.one;
                var hit = close.gameObject.AddComponent<LovePlusRoundedRectGraphic>(); hit.Configure(14); hit.color = new Color(0, 0, 0, .3f);
                var button = close.gameObject.AddComponent<Button>(); button.targetGraphic = hit;
                foreach (var angle in new[] { 45f, -45f })
                {
                    var stroke = LovePlusPhotoAlbumView.Rect("Close X Stroke", close, Vector2.zero, new Vector2(16, 2));
                    stroke.localRotation = Quaternion.Euler(0, 0, angle);
                    stroke.gameObject.AddComponent<Image>().raycastTarget = false;
                }
                button.onClick.AddListener(CloseAlbumDialog);
                if (albumWallpaperPicker)
                {
                    var set = LovePlusPillButton.Create(safe.transform, uiFont, "Set Room Wallpaper", "设置", new Vector2(0, 24), () =>
                    {
                        try
                        {
                            var texture = entry.ResourcePath == null ? albumFullscreenTexture : LovePlusResources.Load<Texture2D>(entry.ResourcePath);
                            var sourcePhotoId = entry.ResourcePath == null ? entry.Record?.id : null;
                            SetRoomWallpaper(texture, sourcePhotoId);
                            AlbumMessage("已设置为壁纸。");
                        }
                        catch (Exception error) { AlbumMessage("壁纸未能设置：" + error.Message); }
                    }, new Vector2(90, 30));
                    var setRect = (RectTransform)set.transform; setRect.anchorMin = setRect.anchorMax = new Vector2(.5f, 0);
                }
                if (entry.Record != null && entry.ResourcePath == null)
                {
                    ActivePhotoAlbum.MarkViewed(entry.Record.id); entry.Record.is_new = false; albumView.MarkViewed(entry.Record.id);
                }
                albumOverlay = albumFullscreenRoot;
            }
            catch (Exception error) { AlbumMessage(error.Message); }
        }

        private void ShowAlbumActions(LovePlusPhotoAlbumEntry entry, RectTransform anchor = null)
        {
            if (albumExporting || albumView.IsTurning) return;
            CloseAlbumDialog();
            var page = (RectTransform)loverInventoryRoot.transform;
            var overlay = LovePlusPhotoAlbumView.Rect("Photo Action Menu Overlay", page, Vector2.zero, Vector2.zero); Stretch(overlay);
            albumActionMenuRoot = overlay.gameObject; albumOverlay = albumActionMenuRoot;
            var dismiss = overlay.gameObject.AddComponent<Image>(); dismiss.color = Color.clear;
            overlay.gameObject.AddComponent<Button>().onClick.AddListener(CloseAlbumDialog);
            const float width = 138, rowWidth = width - 14, rowHeight = rowWidth * 44 / 188, height = 4 * (rowHeight + 3) + 12;
            var position = anchor != null ? (Vector2)page.InverseTransformPoint(anchor.TransformPoint(Vector3.zero)) + new Vector2(-width / 2 + 7, -height / 2 - 10) : Vector2.zero;
            if (position.y - height / 2 < page.rect.yMin + 34 && anchor != null) position.y += height + 28;
            position.x = Mathf.Clamp(position.x, page.rect.xMin + width / 2 + 6, page.rect.xMax - width / 2 - 6);
            position.y = Mathf.Clamp(position.y, page.rect.yMin + height / 2 + 34, page.rect.yMax - height / 2 - 72);
            var panel = LovePlusPhotoAlbumView.Rect("Photo Action List", overlay, position, new Vector2(width, height));
            LovePlusMyroomActionList.Frame(panel);
            panel.gameObject.AddComponent<Button>(); // Keep a click on frame padding inside the menu.
            var content = LovePlusPhotoAlbumView.Rect("Photo Action Rows", panel, Vector2.zero, Vector2.zero); Stretch(content);
            var isPhotoMail = entry.Record?.source == "photo-mail" || entry.Record?.source == "3ds-photo-mail";
            var labels = new[] { "照片详情", "导出图片", isPhotoMail ? "取消照片邮件" : "设为照片邮件", "删除照片" };
            for (var i = 0; i < labels.Length; i++)
            {
                var choice = i;
                var row = LovePlusMyroomActionList.Row(content, uiFont, "Photo Action " + i, labels[i], new Vector2(0, -6 - i * (rowHeight + 3)), new Vector2(rowWidth, rowHeight), () =>
                {
                    CloseAlbumDialog();
                    if (choice == 0) ShowAlbumDetails(entry);
                    else if (choice == 1) ConfirmAlbumExport(new[] { entry });
                    else if (choice == 2)
                    {
                        if (entry.Record != null && entry.Record.source != "3ds-photo-mail")
                        {
                            try
                            {
                                ActivePhotoAlbum.SetPhotoMail(entry.Record.id, !isPhotoMail);
                                RefreshAlbumPage(albumPage);
                                AlbumMessage(!isPhotoMail ? "已加入照片邮件分类。" : "已移出照片邮件分类。");
                            }
                            catch (InvalidOperationException limitError)
                            {
                                AlbumMessage(limitError.Message);
                            }
                            catch (Exception error)
                            {
                                RefreshAlbumPage(albumPage);
                                AlbumMessage("照片邮件设置未完成：" + error.Message);
                            }
                        }
                    }
                    else AlbumConfirm("删除这张照片？\n删除后无法恢复。", () =>
                    {
                        var deletedId = entry.Record?.id ?? Path.GetFileName(Path.GetDirectoryName(entry.ImagePath));
                        ActivePhotoAlbum.Delete(deletedId);
                        SyncRoomWallpaperAfterPhotoDeletion(deletedId);
                        CloseAlbumDialog(); RefreshAlbumPage(albumPage);
                    });
                });
                row.GetComponent<Button>().interactable = i == 3 ||
                    (entry.Record != null && (i == 0 || (i == 1 && entry.IsAvailable) || (i == 2 && entry.Record.source != "3ds-photo-mail")));
            }
        }
        private void ShowAlbumDetails(LovePlusPhotoAlbumEntry entry)
        {
            var record = entry.Record;
            var location = "未记录";
            if (record.background.HasValue)
            {
                backgroundSceneNameCatalog ??= LovePlusBackgroundSceneNameCatalog.LoadFromResources();
                if (backgroundSceneNameCatalog.TryResolve((uint)record.background.Value, out var resolved)) location = resolved;
            }
            var effect = "未记录";
            if (record.camera_filter_item.HasValue)
            {
                loverInventoryText ??= LovePlusFriendMailTextCatalog.LoadFromResources();
                effect = record.camera_filter_item.Value < 0 ? "无" : loverInventoryText.Resolve(0x0402, record.camera_filter_item.Value);
            }
            var taken = DateTime.TryParse(record.taken_at, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var date)
                ? date.ToString("yyyy年M月d日", CultureInfo.InvariantCulture) : "未记录";
            CloseAlbumDialog();
            var album = ActivePhotoAlbum;
            albumDetails = LovePlusPhotoDetailsDialog.Open((RectTransform)loverInventoryRoot.transform, uiFont,
                record.title, taken, location, effect, entry.HasFavoriteState ? record.favorite : (bool?)null,
                (title, favorite) => album.Update(record.id, title, favorite),
                () => { albumDetails = null; albumOverlay = null; RefreshAlbumPage(albumPage); },
                PlayUiSoundEffect);
            albumOverlay = albumDetails.gameObject;
        }

        private void ConfirmAlbumExport(LovePlusPhotoAlbumEntry[] entries)
        {
            if (albumExporting || albumView.IsTurning) return;
            CloseAlbumDialog();
            AlbumPopup().ShowDecision("将 " + entries.Length + " 张照片导出到手机相册？\n游戏内照片会保留。",
                () => ExportAlbumPhotos(entries));
        }

        private void ExportAlbumPhotos(LovePlusPhotoAlbumEntry[] entries)
        {
            if (albumExporting || entries.Length == 0) return;
            albumExporting = true;
            var request = ++albumExportGeneration;
            var owner = loverInventoryRoot;
            RefreshAlbumPage(albumPage);
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var version = new AndroidJavaClass("android.os.Build$VERSION"))
                {
                    if (version.GetStatic<int>("SDK_INT") < 29 && !UnityEngine.Android.Permission.HasUserAuthorizedPermission(UnityEngine.Android.Permission.ExternalStorageWrite))
                    {
                        AlbumPopup().ShowProgress("等待照片保存权限…");
                        var callbacks = new UnityEngine.Android.PermissionCallbacks();
                        callbacks.PermissionGranted += _ =>
                        {
                            if (!IsAlbumExportCurrent(owner, request)) return;
                            // Consume this grant once; duplicate/late permission callbacks cannot export twice.
                            albumExportGeneration++;
                            albumExportCoroutine = StartCoroutine(ExportAlbumPhotosRoutine(entries, owner, albumExportGeneration));
                        };
                        Action<string> denied = _ =>
                        {
                            if (!IsAlbumExportCurrent(owner, request)) return;
                            albumExportGeneration++; albumExporting = false;
                            RefreshAlbumPage(albumPage); AlbumMessage("未获得照片保存权限，照片仍保留在游戏相册中。");
                        };
                        callbacks.PermissionDenied += denied;
                        callbacks.PermissionDeniedAndDontAskAgain += denied;
                        UnityEngine.Android.Permission.RequestUserPermission(UnityEngine.Android.Permission.ExternalStorageWrite, callbacks);
                        return;
                    }
                }
                albumExportCoroutine = StartCoroutine(ExportAlbumPhotosRoutine(entries, owner, request));
            }
            catch (Exception error)
            {
                albumExportGeneration++; albumExporting = false;
                RefreshAlbumPage(albumPage); AlbumMessage("无法开始导出：" + error.Message);
            }
#elif UNITY_IOS && !UNITY_EDITOR
            albumExportCoroutine = StartCoroutine(ExportAlbumPhotosRoutine(entries, owner, request));
#else
            albumExporting = false; RefreshAlbumPage(albumPage);
            AlbumMessage("请在 Android 或 iOS 手机上导出到系统相册。");
#endif
        }

#if UNITY_IOS && !UNITY_EDITOR
        [System.Runtime.InteropServices.DllImport("__Internal")]
        private static extern int LovePlusBeginSaveImageToIosPhotos(string imagePath);

        [System.Runtime.InteropServices.DllImport("__Internal")]
        private static extern int LovePlusPollIosPhotoSaveStatus(int requestId);
#endif

        private bool IsAlbumExportCurrent(GameObject owner, int request) =>
            albumExporting && request == albumExportGeneration && owner != null && loverInventoryRoot == owner && owner.activeInHierarchy;

        private IEnumerator ExportAlbumPhotosRoutine(LovePlusPhotoAlbumEntry[] entries, GameObject owner, int request)
        {
            var succeeded = 0;
            var failures = new List<string>();
            CloseAlbumDialog(); AlbumPopup().ShowProgress("正在导出到手机相册…");
            try
            {
                foreach (var entry in entries)
                {
                    if (!IsAlbumExportCurrent(owner, request)) yield break;
                    AlbumPopup().SetMessage($"正在导出照片：{succeeded + failures.Count} / {entries.Length}");
                    yield return null;
                    if (!IsAlbumExportCurrent(owner, request)) yield break;
#if UNITY_ANDROID && !UNITY_EDITOR
                    try
                    {
                        using (var gallery = new AndroidJavaClass("dev.loveplus.content.PhotoGallery"))
                            gallery.CallStatic<string>("export", entry.ImagePath, "LovePlus_" + entry.Record.id + "_" + Guid.NewGuid().ToString("N").Substring(0, 8) +
                                (entry.Record.image_extension ?? ".png"));
                        succeeded++;
                    }
                    catch (Exception error) { failures.Add(error.Message); }
#elif UNITY_IOS && !UNITY_EDITOR
                    var iosRequestId = 0;
                    try
                    {
                        iosRequestId = LovePlusBeginSaveImageToIosPhotos(entry.ImagePath);
                        if (iosRequestId <= 0)
                            throw new IOException("iOS 相册权限配置缺失或照片文件不存在。");
                    }
                    catch (Exception error)
                    {
                        failures.Add(error.Message);
                        continue;
                    }
                    var iosStatus = 0;
                    while ((iosStatus = LovePlusPollIosPhotoSaveStatus(iosRequestId)) == 0)
                    {
                        yield return null;
                        if (!IsAlbumExportCurrent(owner, request)) yield break;
                    }
                    if (iosStatus == 1)
                        succeeded++;
                    else if (iosStatus == -1)
                        failures.Add("未获得 iOS 相册写入权限，请在系统设置中允许访问相册。");
                    else
                        failures.Add("iOS 系统相册未能保存照片。");
#else
                    failures.Add("系统相册导出仅在手机端可用。");
#endif
                }
            }
            finally
            {
                if (request == albumExportGeneration)
                {
                    albumExporting = false; albumExportCoroutine = null;
                    if (owner != null && loverInventoryRoot == owner && owner.activeInHierarchy)
                    {
                        RefreshAlbumPage(albumPage);
                        AlbumMessage("已导出 " + succeeded + " 张照片到手机相册。" +
                            (failures.Count == 0 ? string.Empty : "\n失败 " + failures.Count + " 张：" + failures[0]));
                    }
                }
            }
        }
    }
}
