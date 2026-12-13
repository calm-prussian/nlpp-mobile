using System;
using System.Linq;
using System.IO;
using LovePlus.Scenario;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

namespace LovePlus.Demo.Editor
{
    public static partial class LovePlusLoverHomeUiSmokeTest
    {
        private static bool testPasswordRewards;

        public static void RunPasswordRewardsFromCommandLine()
        {
            Run(false);
            testPasswordRewards = true;
        }

        private static void TickPasswordRewards(LovePlusPersistentSession session)
        {
            if (stage == 1)
            {
                if (Get<bool>("titleLoading")) return;
                var home = Get<GameObject>("loverHomeRoot");
                if (home?.activeInHierarchy != true)
                {
                    TickActivities(session, home);
                    return;
                }
                Call("SaveFromUi");
                Call("ShowTitle");
                var passwords = new LovePlusPasswordService(new LovePlusJsonSaveStore(Path.Combine(output, "saves")));
                Require(passwords.Redeem("AsciiWeek").Status == LovePlusPasswordStatus.Success, "Gift fixture redemption failed.");
                Require(passwords.Redeem("WMLOVEPLUS").Status == LovePlusPasswordStatus.Success, "Money fixture redemption failed.");
                Call("ShowSaveSelect");
                stage = 2;
                return;
            }
            if (stage == 2)
            {
                var slots = Get<GameObject>("saveSelectRoot");
                if (slots?.activeInHierarchy != true) return;
                var button = slots.GetComponentsInChildren<Button>().Single(value => value.name == "Confirm Selected Slot");
                if (!button.IsInteractable()) return;
                if (button is LovePlusFileSelectSlotButton card && card.Ready?.Invoke() != true) return;
                var pointer = new PointerEventData(EventSystem.current)
                { button = PointerEventData.InputButton.Left, pointerId = 43 };
                ExecuteEvents.Execute(button.gameObject, pointer, ExecuteEvents.pointerDownHandler);
                ExecuteEvents.Execute(button.gameObject, pointer, ExecuteEvents.pointerUpHandler);
                ExecuteEvents.Execute(button.gameObject, pointer, ExecuteEvents.pointerClickHandler);
                stage = 3;
                return;
            }
            var notice = Get<GameObject>("loverPasswordNoticeRoot");
            if (notice?.activeInHierarchy != true) return;
            Require(session.Progression.LoverMode.Inventory.owned[332], "Password gift was not delivered to actual Lover inventory.");
            Require(session.Progression.LoverMode.Wallet.balance == 150, "Password money was not delivered to the actual wallet.");
            Require(Message() == "物品列表中\n已追加送给女朋友的礼物。\n可在呼叫或约会时\n送给女朋友。",
                "Home must announce the inventory receipt and original gifting instructions first.");
            CaptureNotice("password-home-gift");
            Confirm();
            Require(notice.activeInHierarchy && Message() == "通过密码认证\n获得了 LP币（リッチ）奖励。",
                "Home must use the original money receipt after the gift.");
            CaptureNotice("password-home-money");
            Confirm();
            Require(!notice.activeInHierarchy && session.PendingPasswordRewardNotifications == LovePlusPasswordReceiptKind.None,
                "Acknowledging both receipts left a modal or a pending notification.");
            Debug.Log("LOVEPLUS_PASSWORD_HOME_PASS actual loaded Lover slot, gift, money, sequential common dialogs and dismissal");
            Finish();

            string Message() => notice.GetComponentsInChildren<Text>().Single(text => text.name == "Information Message").text;
            void Confirm() => notice.GetComponentsInChildren<Button>().Single(button => button.name == "Information Confirm").onClick.Invoke();
            void CaptureNotice(string name)
            {
                foreach (var size in new[] { new Vector2Int(720, 1600), new Vector2Int(768, 1024) })
                    LovePlusScenarioCapture.Capture(host, output, name + "-" + size.x + "x" + size.y, size.x, size.y);
            }
        }
    }
}
