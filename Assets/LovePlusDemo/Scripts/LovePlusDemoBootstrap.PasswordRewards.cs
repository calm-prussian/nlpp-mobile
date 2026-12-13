using System;
using LovePlus.Scenario;
using UnityEngine;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private GameObject loverPasswordNoticeRoot;
        private LovePlusInformationDialog loverPasswordNoticeDialog;
        private Action loverPasswordNoticeConfirm;

        private bool TryShowLoverPasswordRewardNotice()
        {
            var owner = persistentSession;
            var kind = owner.PendingPasswordRewardNotifications;
            if (kind == LovePlusPasswordReceiptKind.None) return false;
            if (loverPasswordNoticeRoot == null)
            {
                loverPasswordNoticeRoot = CreateSolidPanel("Password Reward Notice", loverHomeRoot.transform,
                    new Color(0, 0, 0, .12f));
                var safe = CreateRectObject("Password Reward Notice Safe Area", loverPasswordNoticeRoot.transform);
                Stretch((RectTransform)safe.transform);
                safe.AddComponent<LovePlusSafeArea>();
                loverPasswordNoticeDialog = LovePlusInformationDialog.Create(safe.transform, uiFont,
                    "Password Reward Notice Dialog", Vector2.zero);
            }
            kind = owner.ConsumePasswordRewardNotification();
            loverPasswordNoticeConfirm = () =>
            {
                if (!ReferenceEquals(owner, persistentSession) || loverHomeRoot?.activeInHierarchy != true ||
                    loverPasswordNoticeRoot?.activeInHierarchy != true) return;
                HideLoverPasswordRewardNotice();
                if (!TryShowLoverPasswordRewardNotice()) ShowLoverHome();
            };
            loverPasswordNoticeDialog.ShowAcknowledgement(kind == LovePlusPasswordReceiptKind.Gift
                ? "物品列表中\n已追加送给女朋友的礼物。\n可在呼叫或约会时\n送给女朋友。"
                : "通过密码认证\n获得了 LP币（リッチ）奖励。", ConfirmLoverPasswordRewardNotice);
            loverPasswordNoticeRoot.SetActive(true);
            return true;
        }

        private void ConfirmLoverPasswordRewardNotice() => loverPasswordNoticeConfirm?.Invoke();

        private void HideLoverPasswordRewardNotice()
        {
            loverPasswordNoticeConfirm = null;
            loverPasswordNoticeRoot?.SetActive(false);
        }
    }
}
