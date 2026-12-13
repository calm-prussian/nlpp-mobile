using System;
using System.Collections.Generic;

namespace LovePlus.Scenario
{
    /// <summary>1021/type9: menu creation is immediate; native1 polls the
    /// current handle and publishes its result only after the view closes.</summary>
    public sealed class LovePlusTutorialPopupSession : IDisposable
    {
        public sealed class Request
        {
            public int Category { get; internal set; }
            public int Item { get; internal set; }
            public int TextIndex { get; internal set; }
            public int TitleIndex { get; internal set; }
            public int ImageIndex { get; internal set; }
            public ushort Buttons { get; internal set; }
            public bool Closing { get; internal set; }
            public bool Completed { get; internal set; }
            public uint Result { get; internal set; }
        }

        private readonly LovePlusGuideState guide;
        private readonly ScenarioRuntime runtime;
        private readonly Func<bool> current;
        private readonly Action<Request> show;
        private readonly Queue<Request> queue = new Queue<Request>();
        private Request handle;
        private bool disposed;

        public Request Visible => queue.Count == 0 ? null : queue.Peek();

        public LovePlusTutorialPopupSession(LovePlusGuideState guide, ScenarioRuntime runtime,
            Func<bool> current, Action<Request> show)
        {
            this.guide = guide;
            this.runtime = runtime ?? throw new ArgumentNullException(nameof(runtime));
            this.current = current ?? throw new ArgumentNullException(nameof(current));
            this.show = show ?? throw new ArgumentNullException(nameof(show));
        }

        public void Configure(NativeCommandRegistry commands)
        {
            if (commands == null) throw new ArgumentNullException(nameof(commands));
            commands.Register(1021, context =>
            {
                RequireCurrent();
                if (!ReferenceEquals(context.Runtime, runtime))
                    throw new InvalidOperationException("Tutorial popup belongs to another VM.");
                var count = context.Arguments.Count;
                if (count >= 4)
                    Open(context.Arguments[count - 1], context.Arguments[count - 2],
                        unchecked((int)context.Arguments[count - 3]),
                        unchecked((ushort)context.Arguments[count - 4]));
                return ScenarioCommandResult.Completed((uint)count);
            }, replace: true);
        }

        public void Open(uint category, uint item, int image, ushort buttons)
        {
            RequireCurrent();
            if (guide == null) throw new NotSupportedException("This slot has no known Guide history.");
            if (buttons != 1 && buttons != 2 && buttons != 6)
                throw new NotSupportedException("This tutorial button kind has not been restored: " + buttons);
            var title = LovePlusLplusPresentation.GuideTextIndex(checked((int)category), 0);
            var index = unchecked(title + (int)item);
            handle = null;
            if (guide.HasSeenTutorial(index)) return;
            //296584 writes both banks before checking the queue or allocating.
            guide.MarkTutorialSeen(index);
            if (queue.Count >= 16) return;
            var request = new Request { Category = (int)category, Item = unchecked((int)item),
                TextIndex = unchecked((ushort)index), TitleIndex = title, ImageIndex = image, Buttons = buttons };
            handle = request;
            queue.Enqueue(request);
            if (queue.Count == 1) show(request);
        }

        public bool BeginClose(Request request, uint result)
        {
            if (!IsCurrent(request) || request.Closing || request.Completed) return false;
            if (result != 1 && (result != 2 || request.Buttons != 2))
                throw new ArgumentOutOfRangeException(nameof(result));
            request.Result = result;
            request.Closing = true;
            return true;
        }

        public bool FinishClose(Request request)
        {
            if (!IsCurrent(request) || !request.Closing || request.Completed) return false;
            request.Completed = true;
            queue.Dequeue();
            if (queue.Count != 0) show(queue.Peek());
            return true;
        }

        public bool PollBusy()
        {
            RequireCurrent();
            if (handle == null) return false;
            if (!handle.Completed) return true;
            runtime.GameState.WriteGlobal(0, handle.Result);
            handle = null; //3ee110 clears the handle; later polls do not publish again.
            return false;
        }

        private bool IsCurrent(Request request) => !disposed && current() &&
            request != null && ReferenceEquals(Visible, request);

        private void RequireCurrent()
        {
            if (disposed) throw new ObjectDisposedException(nameof(LovePlusTutorialPopupSession));
            if (!current()) throw new InvalidOperationException("Tutorial popup belongs to a retired slot or VM.");
        }

        public void Dispose()
        {
            disposed = true;
            handle = null;
            queue.Clear();
        }
    }
}
