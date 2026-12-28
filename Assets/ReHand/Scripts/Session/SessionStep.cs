using System.Collections;
using UnityEngine;

namespace ReHand.Session
{
    /// <summary>A screen or activity that fills a slot of SessionManager, such as the tutorial or the questionnaire.</summary>
    public abstract class SessionStep : MonoBehaviour
    {
        /// <summary>Does the whole step. The session goes on when it ends.</summary>
        public abstract IEnumerator Run();

        /// <summary>Called when the step is skipped, in the middle of Run. Hide everything it shows here.</summary>
        public virtual void OnSkipped() { }
    }
}
