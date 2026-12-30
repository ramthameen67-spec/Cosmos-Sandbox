#if ENABLE_INPUT_SYSTEM
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.UI;

namespace Cosmos.Runtime.NewInput
{
    /// <summary>Input System implementation; compiled only when the package is installed and active.</summary>
    sealed class InputSystemBackend : IInputBackend
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Register() { CosmosInput.Register(new InputSystemBackend()); }

        static bool Touching
        {
            get
            {
                Touchscreen t = Touchscreen.current;
                return t != null && (t.primaryTouch.press.isPressed || t.primaryTouch.press.wasReleasedThisFrame);
            }
        }

        public Vector2 PointerPosition
        {
            get
            {
                if (Touching) return Touchscreen.current.primaryTouch.position.ReadValue();
                Mouse m = Mouse.current;
                return m != null ? m.position.ReadValue() : Vector2.zero;
            }
        }

        public bool PrimaryDown
        {
            get
            {
                Touchscreen t = Touchscreen.current;
                if (t != null && t.primaryTouch.press.wasPressedThisFrame) return true;
                Mouse m = Mouse.current;
                return m != null && m.leftButton.wasPressedThisFrame;
            }
        }

        public bool PrimaryHeld
        {
            get
            {
                Touchscreen t = Touchscreen.current;
                if (t != null && t.primaryTouch.press.isPressed) return true;
                Mouse m = Mouse.current;
                return m != null && m.leftButton.isPressed;
            }
        }

        public bool PrimaryUp
        {
            get
            {
                Touchscreen t = Touchscreen.current;
                if (t != null && t.primaryTouch.press.wasReleasedThisFrame) return true;
                Mouse m = Mouse.current;
                return m != null && m.leftButton.wasReleasedThisFrame;
            }
        }

        public bool SecondaryDown { get { return Mouse.current != null && Mouse.current.rightButton.wasPressedThisFrame; } }
        public bool SecondaryHeld { get { return Mouse.current != null && Mouse.current.rightButton.isPressed; } }
        public bool MiddleHeld { get { return Mouse.current != null && Mouse.current.middleButton.isPressed; } }

        public float ScrollNotches
        {
            get
            {
                Mouse m = Mouse.current;
                if (m == null) return 0f;
                float y = m.scroll.ReadValue().y;
                return Mathf.Abs(y) > 10f ? y / 120f : y;
            }
        }

        public int TouchCount
        {
            get
            {
                Touchscreen t = Touchscreen.current;
                if (t == null) return 0;
                int c = 0;
                foreach (TouchControl tc in t.touches) if (tc.press.isPressed) c++;
                return c;
            }
        }

        public Vector2 Touch(int index)
        {
            Touchscreen t = Touchscreen.current;
            if (t == null) return Vector2.zero;
            int c = 0;
            foreach (TouchControl tc in t.touches)
            {
                if (!tc.press.isPressed) continue;
                if (c == index) return tc.position.ReadValue();
                c++;
            }
            return Vector2.zero;
        }

        static Key Map(CosmosKey k)
        {
            switch (k)
            {
                case CosmosKey.Space: return Key.Space;
                case CosmosKey.Escape: return Key.Escape;
                case CosmosKey.Delete: return Key.Delete;
                case CosmosKey.F: return Key.F;
                case CosmosKey.Home: return Key.Home;
                case CosmosKey.Tab: return Key.Tab;
                case CosmosKey.M: return Key.M;
                case CosmosKey.W: return Key.W;
                case CosmosKey.A: return Key.A;
                case CosmosKey.S: return Key.S;
                case CosmosKey.D: return Key.D;
                case CosmosKey.Q: return Key.Q;
                case CosmosKey.E: return Key.E;
                case CosmosKey.Plus: return Key.Equals;
                case CosmosKey.Minus: return Key.Minus;
                case CosmosKey.O: return Key.O;
                case CosmosKey.L: return Key.L;
                case CosmosKey.F12: return Key.F12;
                case CosmosKey.C: return Key.C;
                case CosmosKey.Z: return Key.Z;
                case CosmosKey.Y: return Key.Y;
                case CosmosKey.Control: return Key.LeftCtrl;
                default: return Key.LeftShift;
            }
        }

        public bool KeyDown(CosmosKey k)
        {
            Keyboard kb = Keyboard.current;
            if (kb == null) return false;
            if (k == CosmosKey.Plus && kb.numpadPlusKey.wasPressedThisFrame) return true;
            if (k == CosmosKey.Minus && kb.numpadMinusKey.wasPressedThisFrame) return true;
            return kb[Map(k)].wasPressedThisFrame;
        }

        public bool KeyHeld(CosmosKey k)
        {
            Keyboard kb = Keyboard.current;
            if (kb == null) return false;
            if (k == CosmosKey.Control)    // Ctrl on Windows/Linux, Cmd on macOS
                return kb[Key.LeftCtrl].isPressed || kb[Key.RightCtrl].isPressed || kb[Key.LeftCommand].isPressed || kb[Key.RightCommand].isPressed;
            return kb[Map(k)].isPressed;
        }

        public void AddUiModule(GameObject es)
        {
            InputSystemUIInputModule module = es.AddComponent<InputSystemUIInputModule>();
            module.AssignDefaultActions();
        }
    }
}
#endif
