using System;

namespace LovePlus.Scenario
{
    /// <summary>Original taskC0 ItemSpriteProcess. Geometry and resource output
    /// belong to the view; request acceptance, clocks and state belong here.
    /// 3a27e0/3a1720/3a23e4/3a1f64/3a1efc, locked retail code.bin.</summary>
    public sealed class LovePlusItemSpriteProcess : IDisposable
    {
        public sealed class Request
        {
            public byte Category { get; }
            public short Item { get; }
            public uint Icon { get; }
            public string Name { get; }
            public bool? Giving { get; }
            public Request(byte category, short item, uint icon, string name, bool? giving)
            {
                Category = category; Item = item; Icon = icon;
                Name = name ?? throw new ArgumentNullException(nameof(name)); Giving = giving;
            }
        }

        //Original74f50c builds(400,240,0),(320,240,0);7537f0 reads
        //the FIRST vector's x/y, then constructs92±distance and speed.
        private static readonly float[] ScreenDistance = { 400f, 240f };
        private const float RestPosition = 92f;
        private bool initialized, disposed, baseReady, geometryReady, itemReady;
        private long lastNanoseconds, holdNanoseconds, resourceGeneration;
        private int resumeState;
        private float fade;
        public int State { get; private set; }
        public byte Screen { get; private set; } = 1;
        public byte RequestedScreen { get; private set; } = 1;
        public bool Giving { get; private set; }
        public bool IsRetired => disposed;
        public bool CloseRequested { get; private set; }
        public bool Visible { get; private set; }
        public float Position { get; private set; }
        public float Alpha { get; private set; } = 1f;
        public Request CurrentRequest { get; private set; }
        public long ResourceGeneration => resourceGeneration;
        public long HoldNanoseconds => holdNanoseconds;
        public long LastNanoseconds => lastNanoseconds;
        public float Fade => fade;
        public int ResumeState => resumeState;
        public event Action<Request, long> ResourceRequested;
        public event Action<Request, long> ResourceReleased;
        //The view prepares text/icon on state4/5. Same-icon reuse retains old
        //request/name exactly as3a23e4; Giving remains a separate process byte.
        public event Action<Request> PreparePresentation;
        public event Action DestroyItemPresentation;

        public void Initialize(byte screen, long nanoseconds)
        {
            RequireOpen(); ValidateScreen(screen);
            if (initialized) throw new InvalidOperationException("ItemSpriteProcess was already initialized.");
            initialized = true; Screen = RequestedScreen = screen; State = 2;
            lastNanoseconds = nanoseconds;
        }

        //Resource callbacks must hold the process, never persisted inventory.
        public void SetBaseResourcesReady(bool ready) { RequireOpen(); baseReady = ready; }
        public void SetGeometryReady(bool ready) { RequireOpen(); geometryReady = ready; }
        public bool CompleteItemResource(long generation, bool ready)
        {
            if (disposed || CurrentRequest == null || generation != resourceGeneration) return false;
            itemReady = ready; return true;
        }

        /// <summary>351/352 first write+93, even if3a23e4 rejects3/4/5.
        /// The adapter must reject missing category/invalid native ID BEFORE
        /// calling this method, exactly like3a1d40/3a1c54/3ec6a8.</summary>
        public bool TryRequest(Request request)
        {
            RequireOpen(); if (request == null) throw new ArgumentNullException(nameof(request));
            if (request.Giving.HasValue) Giving = request.Giving.Value;
            if (request.Icon == 0 || State == 3 || State == 4 || State == 5) return false;
            if (State != 0) State = 3;
            CloseRequested = false;
            if (CurrentRequest != null && CurrentRequest.Icon == request.Icon)
            {
                State = 4; //No load, no name copy and no hold reset here.
                return true;
            }
            ReleaseItem();
            CurrentRequest = request; itemReady = false;
            resourceGeneration = checked(resourceGeneration + 1);
            ResourceRequested?.Invoke(CurrentRequest, resourceGeneration);
            return true;
        }

        //349→3ea9dc→728388→3a23b0. There is no proved touch-close producer.
        public void Close()
        {
            RequireOpen(); if (State != 1) CloseRequested = true;
        }

        //Native Scene messagekind0x10(3a1efc), separate from349.
        public void ChangeScreen(byte screen)
        {
            RequireOpen(); ValidateScreen(screen); RequestedScreen = screen; fade = 1f;
            if (State <= 5) Screen = screen;
            else if (State == 6 || State == 8) { resumeState = State; State = 9; }
            else if (State == 7) State = 9;
        }

        public void Tick(long nanoseconds)
        {
            RequireOpen();
            if (!initialized) throw new InvalidOperationException("ItemSpriteProcess requires its initial task start.");
            var elapsed = unchecked(nanoseconds - lastNanoseconds);
            switch (State)
            {
                case 0: break;
                case 1: CloseRequested = false; break;
                case 2:
                    //3a1fb0 requires all3base ready flags then3a1890 geometry.
                    if (baseReady && geometryReady) { Visible = false; State = 1; }
                    break;
                case 3:
                    if (itemReady) State = CloseRequested ? 1 : 4;
                    break;
                case 4:
                case 5:
                    PreparePresentation?.Invoke(CurrentRequest);
                    if (geometryReady) Screen = RequestedScreen;
                    if (CloseRequested) { State = 1; break; }
                    if (State == 4)
                    {
                        if (geometryReady)
                        {
                            Position = RestPosition + (Giving ? -ScreenDistance[Screen] : ScreenDistance[Screen]);
                            Visible = true;
                        }
                        State = 6;
                    }
                    else
                    {
                        if (geometryReady) { fade = 0f; Alpha = 0f; Visible = true; }
                        State = 7;
                    }
                    break;
                case 6:
                    if (geometryReady)
                    {
                        var movement = ScreenDistance[Screen] * Step(elapsed, 0.0033333334140479565f);
                        Position = Giving ? Position + movement : Position - movement;
                        if (Giving ? Position >= RestPosition : Position <= RestPosition)
                        { Position = RestPosition; holdNanoseconds = 0; State = 8; }
                    }
                    break;
                case 7:
                    if (geometryReady)
                    {
                        fade += Step(elapsed, 0.005f);
                        if (fade >= 1f) { fade = 1f; State = resumeState; }
                        Alpha = fade * fade;
                    }
                    break;
                case 8:
                    if (Screen != RequestedScreen)
                    {
                        RequestedScreen = Screen; State = 9;
                    }
                    else
                    {
                        holdNanoseconds = unchecked(holdNanoseconds + elapsed);
                        if (CloseRequested || holdNanoseconds / 1000000L >= 4000L) State = 10;
                    }
                    break;
                case 9:
                    if (geometryReady)
                    {
                        fade -= Step(elapsed, 0.005f);
                        //3a1dbc: strict below0, unlike the >=1 fade-in test.
                        if (fade < 0f) { fade = 0f; State = 5; }
                        Alpha = fade * fade;
                    }
                    break;
                case 10:
                    if (geometryReady)
                    {
                        var movement = ScreenDistance[Screen] * Step(elapsed, 0.0033333334140479565f);
                        Position = Giving ? Position + movement : Position - movement;
                        var end = RestPosition + (Giving ? ScreenDistance[Screen] : -ScreenDistance[Screen]);
                        if (Giving ? Position >= end : Position <= end)
                        {
                            Position = end; Visible = false;
                            DestroyItemPresentation?.Invoke(); ReleaseItem(); State = 1;
                        }
                    }
                    break;
            }
            //3a2374 samples clock after EVERY update, including unavailable
            //resources. One UI frame supplies one stable monotonic sample.
            lastNanoseconds = nanoseconds;
        }

        private static float Step(long elapsedNanoseconds, float rate)
        {
            var value = (float)(elapsedNanoseconds / 1000000L) * rate;
            return value >= 1f ? 0.1f : value;
        }
        private void ReleaseItem()
        {
            var old = CurrentRequest; var generation = resourceGeneration;
            CurrentRequest = null; itemReady = false;
            if (old != null) ResourceReleased?.Invoke(old, generation);
        }
        private void RequireOpen() { if (disposed) throw new ObjectDisposedException(nameof(LovePlusItemSpriteProcess)); }
        private static void ValidateScreen(byte screen)
        { if (screen > 1) throw new ArgumentOutOfRangeException(nameof(screen)); }
        public void Dispose()
        {
            if (disposed) return;
            disposed = true; Visible = false;
            DestroyItemPresentation?.Invoke(); ReleaseItem();
            resourceGeneration = checked(resourceGeneration + 1);
            ResourceRequested = null; ResourceReleased = null;
            PreparePresentation = null; DestroyItemPresentation = null;
        }
    }
}
