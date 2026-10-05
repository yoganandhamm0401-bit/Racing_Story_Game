using UnityEngine;
using UnityEngine.EventSystems;

namespace RacingStory.Cars
{
    // Press-and-hold button that reports held / released. Tracks each finger by id, so
    // several buttons work at once, a thumb can slide from one button onto the next, and a
    // finger sliding off releases the button.
    public class HoldButton : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler, IPointerEnterHandler
    {
        public System.Action<bool> onChange;
        readonly System.Collections.Generic.HashSet<int> pointers = new System.Collections.Generic.HashSet<int>();

        public void OnPointerDown(PointerEventData e) { pointers.Add(e.pointerId); Set(); }
        public void OnPointerUp(PointerEventData e) { pointers.Remove(e.pointerId); Set(); }
        public void OnPointerExit(PointerEventData e) { if (pointers.Remove(e.pointerId)) Set(); }
        public void OnPointerEnter(PointerEventData e)
        {
            // a finger (touch ids are >= 0) already down elsewhere slid onto this button
            if (e.pointerId >= 0 && e.eligibleForClick == false && IsTouchDown(e.pointerId)) { pointers.Add(e.pointerId); Set(); }
        }

        static bool IsTouchDown(int id)
        {
            for (int i = 0; i < Input.touchCount; i++)
            {
                var t = Input.GetTouch(i);
                if (t.fingerId == id && t.phase != TouchPhase.Ended && t.phase != TouchPhase.Canceled) return true;
            }
            return false;
        }

        void Set() => onChange?.Invoke(pointers.Count > 0);

        void OnDisable() { pointers.Clear(); Set(); }
    }
}
