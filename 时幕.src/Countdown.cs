using System;
using System.Globalization;

namespace Liubai
{
    // 从单调时钟计算剩余时间。界面卡顿或最小化时不会漏掉秒数。
    internal sealed class Countdown
    {
        private readonly TimeSpan duration;
        private TimeSpan start;
        private TimeSpan remaining;
        public bool Paused { get; private set; }
        public bool Finished { get; private set; }

        public Countdown(int seconds, TimeSpan now)
        {
            if (seconds < 1) throw new ArgumentOutOfRangeException("seconds");
            duration = TimeSpan.FromSeconds(seconds);
            Restart(now);
        }

        public void Restart(TimeSpan now)
        {
            remaining = duration;
            start = now;
            Paused = Finished = false;
        }

        public TimeSpan RemainingAt(TimeSpan now)
        {
            if (Finished) return TimeSpan.Zero;
            if (Paused) return remaining;
            TimeSpan left = remaining - (now - start);
            if (left > TimeSpan.Zero) return left;
            Finished = true;
            return TimeSpan.Zero;
        }

        public void TogglePause(TimeSpan now)
        {
            TimeSpan left = RemainingAt(now);
            if (Finished) return;
            remaining = left;
            start = now;
            Paused = !Paused;
        }

        public int SecondsLeft(TimeSpan now)
        {
            return (int)Math.Ceiling(RemainingAt(now).TotalSeconds);
        }

        public static string Format(int seconds, bool showHours)
        {
            return TimeSpan.FromSeconds(seconds).ToString(showHours ? @"hh\:mm\:ss" : @"mm\:ss",
                                                           CultureInfo.InvariantCulture);
        }
    }
}
