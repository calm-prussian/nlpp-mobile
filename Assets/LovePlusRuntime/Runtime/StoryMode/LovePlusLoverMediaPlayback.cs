using System;

namespace LovePlus.Scenario
{
    //ItemHome 26cd40 -> 6ccf08. Music is a temporary BGM handle; selecting it
    //does not consume the CD or write a persistent player preference.
    public sealed class LovePlusLoverMediaPlayback : IDisposable
    {
        private readonly LovePlusLoverSharedStock stock;
        private readonly Func<uint?> currentMusic;
        private readonly Action<uint> playMusic;
        private readonly Action<uint> stopMusic;
        private uint? previousMusic;
        public int? PlayingItem { get; private set; }
        public LovePlusLoverMediaPlayback(LovePlusLoverSharedStock stock,
            Func<uint?> currentMusic, Action<uint> playMusic, Action<uint> stopMusic)
        {
            this.stock = stock ?? throw new ArgumentNullException(nameof(stock));
            this.currentMusic = currentMusic ?? throw new ArgumentNullException(nameof(currentMusic));
            this.playMusic = playMusic ?? throw new ArgumentNullException(nameof(playMusic));
            this.stopMusic = stopMusic ?? throw new ArgumentNullException(nameof(stopMusic));
        }
        //Original 72da00/72da28 table at 7b6850: 30 CD tracks then six films.
        public static bool IsMusic(int item)
        {
            if (item < 0 || item >= 36) throw new ArgumentOutOfRangeException(nameof(item));
            return item < 30;
        }
        public static uint MusicSelector(int item)
        {
            if (!IsMusic(item)) throw new NotSupportedException("This item uses the original film player.");
            return 0x01000000u + (uint)(item < 20 ? 470 + item : 460 + item - 20);
        }
        public void Play(int item)
        {
            var selector = MusicSelector(item);
            if (!stock.IsOwned(1, item)) throw new InvalidOperationException("This CD is not owned.");
            if (PlayingItem.HasValue) throw new InvalidOperationException("Stop the current CD before selecting another.");
            var previous = currentMusic(); //Original 6db3f4 before 6ccf08.
            playMusic(selector);
            previousMusic = previous;
            PlayingItem = item;
        }
        public void Stop()
        {
            if (!PlayingItem.HasValue) return;
            stopMusic(200); //6ccfc0 -> 6db608(200).
            if (previousMusic.HasValue) playMusic(previousMusic.Value);
            previousMusic = null;
            PlayingItem = null;
        }
        public void Dispose() => Stop();
    }
}
