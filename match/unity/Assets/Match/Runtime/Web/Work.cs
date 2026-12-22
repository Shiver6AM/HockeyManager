#nullable enable
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace HockeyGM.Game
{
    /// <summary>
    /// Work that takes a while: painting jerseys, making sounds. It runs on other threads, except in a browser, which gives
    /// Unity none: there the jobs wait in line and <see cref="Tick"/> does one a frame.
    /// </summary>
    public static class Work
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        /// <summary>One job a frame on the main thread, instead of threads. (Settable for tests.)</summary>
        public static bool InLine = true;
#else
        /// <summary>One job a frame on the main thread, instead of threads. (Settable for tests.)</summary>
        public static bool InLine;
#endif
        private static readonly Queue<Action> Line = new Queue<Action>(), Later = new Queue<Action>();

        /// <summary>Jobs still in line.</summary>
        public static int Waiting => Line.Count + Later.Count;

        /// <param name="patient">Let other jobs in line go first.</param>
        public static Task<T> Run<T>(Func<T> job, bool patient = false)
        {
            if (!InLine) return Task.Run(job);
            var done = new TaskCompletionSource<T>();
            (patient ? Later : Line).Enqueue(() =>
            {
                try
                {
                    done.SetResult(job());
                }
                catch (Exception e)
                {
                    done.SetException(e);
                }
            });
            return done.Task;
        }

        /// <summary>Do the next job in line, if there is one. Every frame, on the main thread.</summary>
        public static void Tick()
        {
            if (Line.Count > 0) Line.Dequeue()();
            else if (Later.Count > 0) Later.Dequeue()();
        }

        /// <summary>Do them all now.</summary>
        public static void Finish()
        {
            while (Waiting > 0) Tick();
        }
    }
}
