using System;

namespace NINA.Plugins.PolarAlignment {
    /// <summary>The controller answered a move with an error, so nothing moved.</summary>
    public class MoveRefusedException : Exception {
        public MoveRefusedException(string message) : base(message) { }
    }
}
