using UnityEngine;
using UnityEngine.EventSystems;

namespace Cosmos.Runtime
{
    public enum CosmosKey { Space, Escape, Delete, F, Home, Tab, M, W, A, S, D, Q, E, Plus, Minus, O, L, F12, Shift, Control, C, Z, Y }

    /// <summary>One input backend: the legacy Input Manager (below) or the Input System adapter assembly.</summary>
    public interface IInputBackend
    {
        Vector2 PointerPosition { get; }
        bool PrimaryDown { get; }
        bool PrimaryHeld { get; }
        bool PrimaryUp { get; }
        bool SecondaryDown { get; }
        bool SecondaryHeld { get; }
        bool MiddleHeld { get; }
        float ScrollNotches { get; }
        int TouchCount { get; }
        Vector2 Touch(int index);
        bool KeyDown(CosmosKey key);
        bool KeyHeld(CosmosKey key);
        void AddUiModule(GameObject eventSystem);
    }

    public static class CosmosInput
    {
        static IInputBackend backend;

        /// <summary>Called by the Input System adapter before the scene loads.</summary>
        public static void Register(IInputBackend b) { backend = b; }

        public static IInputBackend Current
        {
            get
            {
                if (backend == null)
                {
#if ENABLE_LEGACY_INPUT_MANAGER
                    backend = new LegacyInput();
#else
                    Debug.LogError("Cosmos: no input backend. Install the Input System package or set Player > Active Input Handling to 'Both'.");
                    backend = new NullInput();
#endif
                }
                return backend;
            }
        }
    }

#if ENABLE_LEGACY_INPUT_MANAGER
    sealed class LegacyInput : IInputBackend
    {
        static bool Ended(TouchPhase p) { return p == TouchPhase.Ended || p == TouchPhase.Canceled; }
        public Vector2 PointerPosition { get { return Input.touchCount > 0 ? Input.GetTouch(0).position : (Vector2)Input.mousePosition; } }
        public bool PrimaryDown { get { return Input.touchCount > 0 ? Input.GetTouch(0).phase == TouchPhase.Began : Input.GetMouseButtonDown(0); } }
        public bool PrimaryHeld { get { return Input.touchCount > 0 ? !Ended(Input.GetTouch(0).phase) : Input.GetMouseButton(0); } }
        public bool PrimaryUp { get { return Input.touchCount > 0 ? Ended(Input.GetTouch(0).phase) : Input.GetMouseButtonUp(0); } }
        public bool SecondaryDown { get { return Input.GetMouseButtonDown(1); } }
        public bool SecondaryHeld { get { return Input.GetMouseButton(1); } }
        public bool MiddleHeld { get { return Input.GetMouseButton(2); } }
        public float ScrollNotches { get { return Input.mouseScrollDelta.y; } }
        public int TouchCount { get { return Input.touchCount; } }
        public Vector2 Touch(int index) { return Input.GetTouch(index).position; }

        static KeyCode Map(CosmosKey k)
        {
            switch (k)
            {
                case CosmosKey.Space: return KeyCode.Space;
                case CosmosKey.Escape: return KeyCode.Escape;
                case CosmosKey.Delete: return KeyCode.Delete;
                case CosmosKey.F: return KeyCode.F;
                case CosmosKey.Home: return KeyCode.Home;
                case CosmosKey.Tab: return KeyCode.Tab;
                case CosmosKey.M: return KeyCode.M;
                case CosmosKey.W: return KeyCode.W;
                case CosmosKey.A: return KeyCode.A;
                case CosmosKey.S: return KeyCode.S;
                case CosmosKey.D: return KeyCode.D;
                case CosmosKey.Q: return KeyCode.Q;
                case CosmosKey.E: return KeyCode.E;
                case CosmosKey.Plus: return KeyCode.Equals;
                case CosmosKey.Minus: return KeyCode.Minus;
                case CosmosKey.O: return KeyCode.O;
                case CosmosKey.L: return KeyCode.L;
                case CosmosKey.F12: return KeyCode.F12;
                case CosmosKey.C: return KeyCode.C;
                case CosmosKey.Z: return KeyCode.Z;
                case CosmosKey.Y: return KeyCode.Y;
                case CosmosKey.Control: return KeyCode.LeftControl;
                default: return KeyCode.LeftShift;
            }
        }

        public bool KeyDown(CosmosKey k)
        {
            if (k == CosmosKey.Plus && Input.GetKeyDown(KeyCode.KeypadPlus)) return true;
            if (k == CosmosKey.Minus && Input.GetKeyDown(KeyCode.KeypadMinus)) return true;
            return Input.GetKeyDown(Map(k));
        }

        public bool KeyHeld(CosmosKey k)
        {
            if (k == CosmosKey.Control)    // Ctrl on Windows/Linux, Cmd on macOS
                return Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl) || Input.GetKey(KeyCode.LeftCommand) || Input.GetKey(KeyCode.RightCommand);
            return Input.GetKey(Map(k));
        }
        public void AddUiModule(GameObject es) { es.AddComponent<StandaloneInputModule>(); }
    }
#endif

    sealed class NullInput : IInputBackend
    {
        public Vector2 PointerPosition { get { return Vector2.zero; } }
        public bool PrimaryDown { get { return false; } }
        public bool PrimaryHeld { get { return false; } }
        public bool PrimaryUp { get { return false; } }
        public bool SecondaryDown { get { return false; } }
        public bool SecondaryHeld { get { return false; } }
        public bool MiddleHeld { get { return false; } }
        public float ScrollNotches { get { return 0f; } }
        public int TouchCount { get { return 0; } }
        public Vector2 Touch(int index) { return Vector2.zero; }
        public bool KeyDown(CosmosKey key) { return false; }
        public bool KeyHeld(CosmosKey key) { return false; }
        public void AddUiModule(GameObject es) { }
    }
}
