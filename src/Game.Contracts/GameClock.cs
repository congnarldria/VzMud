using System;

namespace Game.Core
{
    /// <summary>Injectable clock so combat heartbeats can be tested without waiting on wall time.</summary>
    public interface IGameClock
    {
        long NowMs { get; }
    }

    /// <summary>Wall-clock time used by the live server.</summary>
    public sealed class SystemGameClock : IGameClock
    {
        public long NowMs
        {
            get { return DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(); }
        }
    }

    /// <summary>Manually advanced clock for deterministic combat tests.</summary>
    public sealed class ManualGameClock : IGameClock
    {
        public ManualGameClock(long nowMs = 0)
        {
            NowMs = nowMs;
        }

        public long NowMs { get; set; }

        public void Advance(long ms)
        {
            if (ms > 0)
            {
                NowMs += ms;
            }
        }
    }
}
