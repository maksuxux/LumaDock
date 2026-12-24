namespace LumaDock
{
    internal enum TimerSignal { None, OrdinaryDone, Work, Rest, CycleDone }

    // One monotonic clock drives both modes. No extra thread, timer or persisted
    // state. An ordinary countdown can be parked without losing a millisecond.
    internal sealed class FocusCycle
    {
        public const int Rounds = 4;
        public const int WorkSeconds = 25 * 60, RestSeconds = 5 * 60;
        readonly Countdown ordinary = new Countdown();
        readonly Countdown interval = new Countdown();
        long nextBoundary;

        public Countdown Current { get { return Enabled ? interval : ordinary; } }
        public bool Enabled { get; private set; }
        public bool Started { get; private set; }
        public bool Resting { get; private set; }
        public int Completed { get; private set; }
        public int Round { get { return Resting || interval.Finished ? Completed : Completed + 1; } }

        public bool Enter()
        {
            // The caller must explicitly pause an active countdown first.
            if (Enabled || ordinary.Running) return false;
            Enabled = true;
            ResetCycle();
            return true;
        }

        public void Leave()
        {
            Enabled = false;
            ResetCycle();
        }

        void ResetCycle()
        {
            interval.Set(WorkSeconds);
            nextBoundary = 0;
            Started = Resting = false;
            Completed = 0;
        }

        public TimerSignal Toggle(long now)
        {
            // A press on a just-expired timer should not restart it by accident.
            TimerSignal signal = Update(now);
            if (signal == TimerSignal.OrdinaryDone || signal == TimerSignal.CycleDone)
                return signal;

            if (Enabled && interval.Finished) ResetCycle();
            Current.Toggle(now);
            if (Enabled)
            {
                Started = true;
                if (interval.Running) nextBoundary = now + interval.Remaining(now);
            }
            return signal;
        }

        public TimerSignal Update(long now)
        {
            if (!Enabled) return ordinary.Update(now) ? TimerSignal.OrdinaryDone : TimerSignal.None;
            TimerSignal signal = TimerSignal.None;
            // Each phase starts at the planned end of the last one. After a
            // delayed UI tick, advance at most seven phases and notify only once.
            while (interval.Update(now))
            {
                if (!Resting && ++Completed == Rounds) return TimerSignal.CycleDone;
                Resting = !Resting;
                interval.Set(Resting ? RestSeconds : WorkSeconds);
                interval.Toggle(nextBoundary);
                nextBoundary += interval.Duration * 1000L;
                signal = Resting ? TimerSignal.Rest : TimerSignal.Work;
            }
            return signal;
        }
    }
}
