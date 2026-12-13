using System;

namespace LovePlus.Scenario
{
    [Serializable]
    public sealed class LovePlusGuideSnapshot
    {
        public int version;
        public byte[] banks;
    }

    /// <summary>The per-slot section22 owner, shared by normal and Retrospect.
    /// Preserve all eight original banks, including the tutorial and Help pairs.</summary>
    public sealed class LovePlusGuideState
    {
        public const int TutorialCount = 307;
        public const int BankBytes = 0x116;
        public const int AppointmentChangeHelpIndex = 71;
        private const int HelpCount = 122;
        private const int HelpSeenOffset = 0xd4;
        private const int HelpNewOffset = 0xe4;
        private readonly byte[] banks;

        private LovePlusGuideState(byte[] bytes) => banks = (byte[])bytes.Clone();

        //4852a0 constructs 39/39/61/61/16/16/23/23 zero bytes.
        public static LovePlusGuideState CreateNew() => new LovePlusGuideState(new byte[BankBytes]);

        public static LovePlusGuideState Restore(LovePlusGuideSnapshot snapshot)
        {
            if (snapshot == null) return null;
            if (snapshot.version != 1 || snapshot.banks == null || snapshot.banks.Length != BankBytes)
                throw new FormatException("The slot Guide requires its original version1 and all eight banks.");
            return new LovePlusGuideState(snapshot.banks);
        }

        public LovePlusGuideSnapshot Capture() => new LovePlusGuideSnapshot
        {
            version = 1,
            banks = (byte[])banks.Clone()
        };

        //484b08 and484f60 preserve signed/out-of-range no-op behavior.
        public bool HasSeenTutorial(int index) => index >= 0 && index < TutorialCount &&
            (banks[index >> 3] & (1 << (index & 7))) != 0;

        public void MarkTutorialSeen(int index)
        {
            if (index < 0 || index >= TutorialCount || HasSeenTutorial(index)) return;
            var mask = (byte)(1 << (index & 7));
            banks[index >> 3] |= mask;
            banks[0x27 + (index >> 3)] |= mask;
        }

        public bool HasNewTutorial(int index) => index >= 0 && index < TutorialCount &&
            (banks[0x27 + (index >> 3)] & (1 << (index & 7))) != 0;

        public void ClearTutorialNew(int index)
        {
            if (index < 0 || index >= TutorialCount) return;
            banks[0x27 + (index >> 3)] &= (byte)~(1 << (index & 7));
        }

        // 484a9c / 484ed4 use the separate 122-bit Help pair.
        public bool HasSeenHelp(int index) => index >= 0 && index < HelpCount &&
            (banks[HelpSeenOffset + (index >> 3)] & (1 << (index & 7))) != 0;

        public void MarkHelpSeen(int index)
        {
            if (index < 0 || index >= HelpCount || HasSeenHelp(index)) return;
            var mask = (byte)(1 << (index & 7));
            banks[HelpSeenOffset + (index >> 3)] |= mask;
            banks[HelpNewOffset + (index >> 3)] |= mask;
        }
    }
}
