using System;

namespace LovePlus.Scenario
{
    /// <summary>The input owner of original taskcb,57fa20/57fc5c. Temporary
    /// KVS notifications belong to the current ScriptProcess, never the save.</summary>
    public sealed class LovePlusFoodInteractionState
    {
        public const uint FromHerResult = 0x3fa17a50;
        public sealed class Snapshot
        {
            public int count = 1;
            public ulong last_touch_ns, deadline_ns;
            public bool from_her, face, choosing, from_me, timed;
        }

        private readonly Action<uint, uint> notify;
        private int count = 1;
        private ulong lastTouch, deadline;
        public bool FromHer { get; private set; }
        public bool Face { get; private set; }
        public bool Choosing { get; private set; }
        public bool FromMe { get; private set; }
        public bool Timed { get; private set; }

        public LovePlusFoodInteractionState(Action<uint, uint> notify)
        { this.notify = notify ?? throw new ArgumentNullException(nameof(notify)); }

        public void Send(uint message, uint duration, ulong nowNanoseconds)
        {
            switch (message)
            {
                case 0x3bc76e1a: ResetInput(); count = 1; break;
                case 0xdaabcaf9: case 0x3bc75b51: case 0xd33eb472:
                    ResetInput(); break;
                case 0xdfcf08ab: FromHer = true; StartTimer(duration, nowNanoseconds); break;
                case 0x6b883766: FromHer = false; Timed = false; break;
                case 0xa7ce0b4d: Face = true; StartTimer(duration, nowNanoseconds); break;
                case 0xbd345786: Face = false; Timed = false; break;
                case 0x9344a8b7: Choosing = true; break;
                case 0xe8115344: Choosing = false; break;
                case 0x8bbae42e: FromMe = true; StartTimer(duration, nowNanoseconds); break;
                case 0xa4c01313: FromMe = false; Timed = false; break;
            }
        }

        private void StartTimer(uint duration, ulong now)
        { Timed = true; deadline = unchecked(now + (ulong)duration * 1000000); }

        private void ResetInput()
        { FromHer = Face = Choosing = FromMe = Timed = false; }

        //57f460 consumes the native press edge, not every held frame.57f564
        //reports a second press as failure, or one press stable for500ms as1.
        //The recorded deadline is not a fabricated timeout result: the script
        //and its wait owner control the observation window independently.
        public void AdvanceFromHer(ulong nowNanoseconds, bool inputAvailable, bool pressed)
        {
            if (FromHer && inputAvailable && pressed)
            {
                count = Math.Max(-1, count - 1);
                lastTouch = nowNanoseconds;
            }
            if (!FromHer) return;
            if (count < 0) notify(FromHerResult, uint.MaxValue);
            else if (count == 0 && unchecked(nowNanoseconds - lastTouch) / 1000000 >= 500)
                notify(FromHerResult, 1);
        }

        public Snapshot Capture() => new Snapshot
        {
            count = count, last_touch_ns = lastTouch, deadline_ns = deadline,
            from_her = FromHer, face = Face, choosing = Choosing, from_me = FromMe, timed = Timed
        };

        public void Restore(Snapshot value)
        {
            if (value == null || value.count < -1) throw new ArgumentException("Invalid original food input state.");
            count = value.count; lastTouch = value.last_touch_ns; deadline = value.deadline_ns;
            FromHer = value.from_her; Face = value.face; Choosing = value.choosing;
            FromMe = value.from_me; Timed = value.timed;
        }
    }
}
