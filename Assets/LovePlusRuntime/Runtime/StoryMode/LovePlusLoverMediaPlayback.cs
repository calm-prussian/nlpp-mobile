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
        //Original ItemHome (0x26cd40 -> 0x6ccf08 -> 0x3611cc) loops the cinema BGM
        //until the player presses Stop, while 0x4c7a34 case 8 loads 0x14f7001b..0x14f70020
        //(EventBackgroundSprites selectors 32..37: rgba8_evg_201..206) into Lyt_ItemPop01.
        public const float OriginalFilmPreviewDurationSeconds = 30f;

        //Original 3611cc table at 7df880[0..5] for DVD items 30..35.
        private static readonly uint[] FilmSelectors =
        {
            0x01000241u, // item 30 (film 0): BGM_077
            0x01000242u, // item 31 (film 1): BGM_078
            0x01000243u, // item 32 (film 2): BGM_079
            0x01000246u, // item 33 (film 3): BGM_082
            0x01000247u, // item 34 (film 4): BGM_083
            0x01000245u, // item 35 (film 5): BGM_081
        };

        //Original 0x4c7a34 case 8: film 0..5 -> 0x14f7001b..0x14f70020 (EventBackgroundSprites 32..37).
        public static uint FilmPreviewEventBgSelector(int item) => (uint)(32 + FilmIndex(item));
        public static string FilmPreviewAsset(int item) =>
            LovePlusEventBackgroundSpriteData.TryResolve(FilmPreviewEventBgSelector(item), out var entry)
                ? entry.Asset
                : null;

        public static bool IsMusic(int item)
        {
            if (item < 0 || item >= 36) throw new ArgumentOutOfRangeException(nameof(item));
            return item < 30;
        }
        public static bool IsFilm(int item)
        {
            if (item < 0 || item >= 36) throw new ArgumentOutOfRangeException(nameof(item));
            return item >= 30;
        }
        public static int FilmIndex(int item)
        {
            if (!IsFilm(item)) throw new NotSupportedException("This item is a music CD, not a film DVD.");
            return item - 30;
        }
        public static string FilmLogicalId(int item) => $"dvd_{FilmIndex(item):D2}";
        public static uint FilmSoundSelector(int item) => FilmSelectors[FilmIndex(item)];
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
        public void PlayFilmAudio(int item)
        {
            var selector = FilmSoundSelector(item);
            if (!stock.IsOwned(1, item)) throw new InvalidOperationException("This DVD is not owned.");
            if (PlayingItem.HasValue) throw new InvalidOperationException("Stop the current media before selecting another.");
            var previous = currentMusic(); //Original 6db3f4 before 6ccf08 -> 3611cc.
            playMusic(selector);
            previousMusic = previous;
            PlayingItem = item;
        }
        public void PauseBackgroundMusicForExternalVideo(int item)
        {
            FilmIndex(item);
            if (!stock.IsOwned(1, item)) throw new InvalidOperationException("This DVD is not owned.");
            if (PlayingItem.HasValue) throw new InvalidOperationException("Stop the current media before selecting another.");
            previousMusic = currentMusic();
            stopMusic(200);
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
