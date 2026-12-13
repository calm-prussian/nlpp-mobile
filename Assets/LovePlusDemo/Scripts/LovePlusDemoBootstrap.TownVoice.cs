using System;
using System.Text;
using LovePlus.Scenario;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        //6cbc1c/6cbe00 copy the TownVoice owner's session payload. Keep local
        //configuration separate from downloaded messages and publishing services,
        //and persist locally in the slot's ScenarioGameState native values.
        private const uint TownVoiceRegionKey = 0x4c790001u;
        private const uint TownVoiceLengthKey = 0x4c790002u;
        private const uint TownVoiceBytesBaseKey = 0x4c790010u;
        private const int TownVoiceMaxBytes = 128;
        private int townVoiceRegionSlot;
        private string townVoiceMessage = "";

        private void LoadPersistedTownVoice()
        {
            var state = persistentSession?.ScenarioState;
            if (state == null) return;
            if (state.TryReadNativeValue(TownVoiceRegionKey, out var slot))
                townVoiceRegionSlot = (int)slot;
            if (state.TryReadNativeValue(TownVoiceLengthKey, out var len) && len <= TownVoiceMaxBytes)
            {
                if (len == 0) { townVoiceMessage = ""; return; }
                var bytes = new byte[len];
                var words = (len + 3) / 4;
                for (uint w = 0; w < words; w++)
                {
                    var word = state.ReadNativeValue(TownVoiceBytesBaseKey + w);
                    for (var b = 0; b < 4; b++)
                    {
                        var idx = (int)(w * 4 + (uint)b);
                        if (idx < bytes.Length) bytes[idx] = (byte)((word >> (b * 8)) & 0xff);
                    }
                }
                try { townVoiceMessage = Encoding.UTF8.GetString(bytes); }
                catch { townVoiceMessage = ""; }
            }
        }

        private void SavePersistedTownVoice(string value, int slot)
        {
            townVoiceMessage = value ?? "";
            townVoiceRegionSlot = Math.Max(0, slot);
            var state = persistentSession?.ScenarioState;
            if (state == null) return;
            state.WriteNativeValue(TownVoiceRegionKey, (uint)townVoiceRegionSlot);
            var bytes = Encoding.UTF8.GetBytes(townVoiceMessage);
            var len = Math.Min(bytes.Length, TownVoiceMaxBytes);
            state.WriteNativeValue(TownVoiceLengthKey, (uint)len);
            var words = (len + 3) / 4;
            for (var w = 0; w < words; w++)
            {
                uint word = 0;
                for (var b = 0; b < 4; b++)
                {
                    var idx = w * 4 + b;
                    if (idx < len) word |= (uint)bytes[idx] << (b * 8);
                }
                state.WriteNativeValue(TownVoiceBytesBaseKey + (uint)w, word);
            }
            TryPersistBrowsingMutation("town-voice-saved");
        }

        private void ShowLoverTownVoice()
        {
            LoadPersistedTownVoice();
            HideLoverTownMap();
            loverTownMapRoot = CreateLoverRoomPage("Town Voice Settings", "城市语音设置");
            var view = loverTownMapRoot.AddComponent<LovePlusTownVoiceUi>();
            view.Build(uiFont, townVoiceMessage, townVoiceRegionSlot,
                index => loverTownMapText.Resolve(0xd300, index),
                (value, slot) =>
                {
                    SavePersistedTownVoice(value, slot);
                    ShowLoverTownMapMenu();
                }, ShowLoverTownMapMenu, PlayUiSoundEffect);
        }
    }
}
