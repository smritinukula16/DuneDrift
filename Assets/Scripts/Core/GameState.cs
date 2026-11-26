namespace DuneDrift.Core
{
    /// <summary>High-level lifecycle of a single run.</summary>
    public enum GameState
    {
        /// <summary>Scene loaded, player frozen on the slope, waiting for the first input.</summary>
        Ready,
        /// <summary>The player is riding; movement, scoring and terrain streaming are active.</summary>
        Playing,
        /// <summary>Time is frozen mid-run; the run resumes exactly where it left off.</summary>
        Paused,
        /// <summary>The rider wiped out and is sliding to a stop; moves to GameOver after a short delay.</summary>
        Crashed,
        /// <summary>The run has ended; waiting for a restart.</summary>
        GameOver
    }
}
