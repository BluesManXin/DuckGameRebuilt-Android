using System;
using System.Collections.Generic;
using System.Globalization;
using Android.Content;
using Android.Graphics;
using Android.OS;
using Android.Views;
using Sdl = SDL3.SDL;

namespace DuckGame.Android
{
    internal static class VirtualInput
    {
        private static readonly HashSet<Sdl.SDL_Scancode> Held = new HashSet<Sdl.SDL_Scancode>();
        private static readonly Handler Handler = new Handler(Looper.MainLooper);

        public static void SetKey(Sdl.SDL_Scancode scancode, bool down)
        {
            lock (Held)
            {
                if (down == Held.Contains(scancode))
                {
                    return;
                }
                if (down)
                {
                    Held.Add(scancode);
                }
                else
                {
                    Held.Remove(scancode);
                }
            }

            var evt = new Sdl.SDL_Event();
            evt.key.type = down
                ? Sdl.SDL_EventType.SDL_EVENT_KEY_DOWN
                : Sdl.SDL_EventType.SDL_EVENT_KEY_UP;
            evt.key.scancode = scancode;
            evt.key.key = 0;
            evt.key.mod = Sdl.SDL_Keymod.SDL_KMOD_NONE;
            evt.key.down = down;
            evt.key.repeat = false;
            evt.key.windowID = 0;
            evt.key.which = 0;
            Sdl.SDL_PushEvent(ref evt);
        }

        public static void Tap(Sdl.SDL_Scancode scancode)
        {
            SetKey(scancode, true);
            Handler.PostDelayed(() => SetKey(scancode, false), 90);
        }

        public static void ReleaseDelayed(Sdl.SDL_Scancode scancode)
        {
            Handler.PostDelayed(() => SetKey(scancode, false), 90);
        }

        public static void ReleaseAll()
        {
            List<Sdl.SDL_Scancode> copy;
            lock (Held)
            {
                copy = new List<Sdl.SDL_Scancode>(Held);
                Held.Clear();
            }
            foreach (Sdl.SDL_Scancode scancode in copy)
            {
                var evt = new Sdl.SDL_Event();
                evt.key.type = Sdl.SDL_EventType.SDL_EVENT_KEY_UP;
                evt.key.scancode = scancode;
                evt.key.down = false;
                Sdl.SDL_PushEvent(ref evt);
            }
        }

        public static void SetStick(int player, float x, float y)
        {
            float magnitude = (float)Math.Sqrt(x * x + y * y);
            bool left = false;
            bool right = false;
            bool up = false;
            bool down = false;

            // Radial dead zone. The old per-axis 0.30 threshold made a
            // shallow diagonal drop one axis (for example, only D instead of
            // W+D). Quantize to eight directions so both axes are always
            // emitted for diagonal octants.
            if (magnitude >= 0.15f)
            {
                double angle = Math.Atan2(y, x);
                int octant = (int)Math.Round(angle / (Math.PI / 4.0));
                if (octant > 4)
                {
                    octant -= 8;
                }
                else if (octant < -4)
                {
                    octant += 8;
                }

                switch (octant)
                {
                    case 0: right = true; break;
                    case 1: right = true; down = true; break;
                    case 2: down = true; break;
                    case 3: left = true; down = true; break;
                    case 4:
                    case -4: left = true; break;
                    case -3: left = true; up = true; break;
                    case -2: up = true; break;
                    case -1: right = true; up = true; break;
                }
            }

            if (player == 1)
            {
                SetKey(Sdl.SDL_Scancode.SDL_SCANCODE_A, left);
                SetKey(Sdl.SDL_Scancode.SDL_SCANCODE_D, right);
                SetKey(Sdl.SDL_Scancode.SDL_SCANCODE_W, up);
                SetKey(Sdl.SDL_Scancode.SDL_SCANCODE_S, down);
            }
            else
            {
                SetKey(Sdl.SDL_Scancode.SDL_SCANCODE_LEFT, left);
                SetKey(Sdl.SDL_Scancode.SDL_SCANCODE_RIGHT, right);
                SetKey(Sdl.SDL_Scancode.SDL_SCANCODE_UP, up);
                SetKey(Sdl.SDL_Scancode.SDL_SCANCODE_DOWN, down);
            }
        }
    }

    /// <summary>
    /// Transparent touch controls with an edit mode:
    ///   EDIT -> drag controls, +/- resize, RESET, DONE.
    /// Layout is persisted in SharedPreferences.
    /// </summary>
    internal sealed class VirtualControlsOverlay : View
    {
        private const string PrefsName = "duckgame_controls";
        private const string KeyPrefix = "control_";

        private sealed class Control
        {
            public string Id;
            public string Label;
            public bool Stick;
            public float BaseWidth;
            public float BaseHeight;
            public float CX;
            public float CY;
            public float Scale = 1f;

            public RectF Bounds
            {
                get
                {
                    float w = BaseWidth * Scale;
                    float h = BaseHeight * Scale;
                    return new RectF(CX - w / 2f, CY - h / 2f, CX + w / 2f, CY + h / 2f);
                }
            }
        }

        private readonly List<Control> _controls = new List<Control>();
        private readonly Dictionary<int, Control> _buttonPointers = new Dictionary<int, Control>();
        private readonly ISharedPreferences _prefs;
        private readonly float _dp;

        private readonly Paint _basePaint;
        private readonly Paint _knobPaint;
        private readonly Paint _buttonPaint;
        private readonly Paint _buttonStroke;
        private readonly Paint _textPaint;
        private readonly Paint _editTextPaint;
        private readonly Paint _selectedPaint;
        private readonly Paint _hintPaint;

        private RectF _editRect;
        private RectF _minusRect;
        private RectF _plusRect;
        private RectF _resetRect;

        private bool _layoutLoaded;
        private bool _editMode;
        private Control _selected;
        private Control _dragging;
        private int _dragPointer = -1;
        private float _dragDX;
        private float _dragDY;

        private int _p1Pointer = -1;
        private int _p2Pointer = -1;
        private float _p1KnobX;
        private float _p1KnobY;
        private float _p2KnobX;
        private float _p2KnobY;

        public VirtualControlsOverlay(Context context) : base(context)
        {
            _dp = Resources.DisplayMetrics.Density;
            _prefs = context.GetSharedPreferences(PrefsName, FileCreationMode.Private);

            _basePaint = new Paint(PaintFlags.AntiAlias);
            _basePaint.Color = global::Android.Graphics.Color.Argb(75, 255, 255, 255);
            _basePaint.SetStyle(Paint.Style.Stroke);
            _basePaint.StrokeWidth = 5f;

            _knobPaint = new Paint(PaintFlags.AntiAlias);
            _knobPaint.Color = global::Android.Graphics.Color.Argb(145, 255, 255, 255);

            _buttonPaint = new Paint(PaintFlags.AntiAlias);
            _buttonPaint.Color = global::Android.Graphics.Color.Argb(90, 0, 0, 0);

            _buttonStroke = new Paint(PaintFlags.AntiAlias);
            _buttonStroke.Color = global::Android.Graphics.Color.Argb(150, 255, 255, 255);
            _buttonStroke.SetStyle(Paint.Style.Stroke);
            _buttonStroke.StrokeWidth = 3f;

            _textPaint = new Paint(PaintFlags.AntiAlias);
            _textPaint.Color = global::Android.Graphics.Color.White;
            _textPaint.TextAlign = Paint.Align.Center;
            _textPaint.TextSize = 27f;

            _editTextPaint = new Paint(PaintFlags.AntiAlias);
            _editTextPaint.Color = global::Android.Graphics.Color.Argb(230, 255, 230, 120);
            _editTextPaint.TextAlign = Paint.Align.Center;
            _editTextPaint.TextSize = 24f;

            _selectedPaint = new Paint(PaintFlags.AntiAlias);
            _selectedPaint.Color = global::Android.Graphics.Color.Argb(230, 255, 220, 80);
            _selectedPaint.SetStyle(Paint.Style.Stroke);
            _selectedPaint.StrokeWidth = 5f;

            _hintPaint = new Paint(PaintFlags.AntiAlias);
            _hintPaint.Color = global::Android.Graphics.Color.Argb(210, 255, 255, 255);
            _hintPaint.TextAlign = Paint.Align.Center;
            _hintPaint.TextSize = 24f;

            SetWillNotDraw(false);
        }

        protected override void OnSizeChanged(int w, int h, int oldw, int oldh)
        {
            base.OnSizeChanged(w, h, oldw, oldh);
            if (!_layoutLoaded)
            {
                BuildDefaultLayout();
                LoadLayout();
                _layoutLoaded = true;
            }
            ClampAll();
            UpdateToolbarLayout();
        }

        private void BuildDefaultLayout()
        {
            _controls.Clear();
            float stick = 110f * _dp;
            float margin = 12f * _dp;
            float bw = 72f * _dp;
            float bh = 36f * _dp;
            float gap = 6f * _dp;

            AddStick("p1", "P1", margin + stick / 2f + 30f * _dp,
                Height - 35f * _dp - margin - stick / 2f, stick);
            AddStick("p2", "P2", Width - margin - stick / 2f - 30f * _dp,
                Height - 35f * _dp - margin - stick / 2f, stick);

            AddButton("menu", "MENU", Width / 2f, margin + 50f * _dp + bh / 2f, 86f * _dp, bh);
            float rowY = Height - 35f * _dp - margin - bh / 2f - 45f * _dp;
            float total = 5f * bw + 4f * gap;
            float first = Width / 2f - total / 2f + bw / 2f;
            AddButton("jump", "JUMP", first, rowY, bw, bh);
            AddButton("shoot", "SHOOT", first + bw + gap, rowY, bw, bh);
            AddButton("grab", "GRAB", first + 2f * (bw + gap), rowY, bw, bh);
            AddButton("quack", "QUACK", first + 3f * (bw + gap), rowY, bw, bh);
            AddButton("ragdoll", "RAG", first + 4f * (bw + gap), rowY, bw, bh);

            float p2bw = 64f * _dp;
            float p2bh = 34f * _dp;
            float p2gap = 6f * _dp;
            float p2total = 6f * p2bw + 5f * p2gap;
            float p2first = Width / 2f - p2total / 2f + p2bw / 2f;
            float p2y = rowY - bh / 2f - gap - p2bh / 2f;
            AddButton("p2jump", "P2 J", p2first, p2y, p2bw, p2bh);
            AddButton("p2shoot", "P2 S", p2first + p2bw + p2gap, p2y, p2bw, p2bh);
            AddButton("p2grab", "P2 G", p2first + 2f * (p2bw + p2gap), p2y, p2bw, p2bh);
            AddButton("p2quack", "P2 Q", p2first + 3f * (p2bw + p2gap), p2y, p2bw, p2bh);
            AddButton("p2ragdoll", "P2 R", p2first + 4f * (p2bw + p2gap), p2y, p2bw, p2bh);
            AddButton("p2join", "P2 START", p2first + 5f * (p2bw + p2gap), p2y, p2bw, p2bh);
        }

        private void AddStick(string id, string label, float cx, float cy, float size)
        {
            _controls.Add(new Control
            {
                Id = id,
                Label = label,
                Stick = true,
                BaseWidth = size,
                BaseHeight = size,
                CX = cx,
                CY = cy
            });
        }

        private void AddButton(string id, string label, float cx, float cy, float width, float height)
        {
            _controls.Add(new Control
            {
                Id = id,
                Label = label,
                BaseWidth = width,
                BaseHeight = height,
                CX = cx,
                CY = cy
            });
        }

        private void LoadLayout()
        {
            foreach (Control control in _controls)
            {
                string raw = _prefs.GetString(KeyPrefix + control.Id, null);
                if (string.IsNullOrEmpty(raw))
                {
                    continue;
                }
                string[] parts = raw.Split(',');
                if (parts.Length != 3 ||
                    !float.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out float cx) ||
                    !float.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float cy) ||
                    !float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float scale))
                {
                    continue;
                }
                control.CX = cx;
                control.CY = cy;
                control.Scale = Math.Max(0.55f, Math.Min(2.2f, scale));
            }
        }

        public void SaveLayout()
        {
            ISharedPreferencesEditor editor = _prefs.Edit();
            foreach (Control control in _controls)
            {
                editor.PutString(KeyPrefix + control.Id,
                    string.Format(CultureInfo.InvariantCulture, "{0:0.##},{1:0.##},{2:0.###}",
                        control.CX, control.CY, control.Scale));
            }
            editor.Apply();
        }

        private void ResetLayout()
        {
            _prefs.Edit().Clear().Apply();
            BuildDefaultLayout();
            _selected = null;
            _dragging = null;
            _dragPointer = -1;
            Invalidate();
        }

        private void UpdateToolbarLayout()
        {
            float margin = 12f * _dp;
            float top = margin + 35f * _dp;
            _editRect = new RectF(margin, top, margin + 64f * _dp, top + 32f * _dp);
            _minusRect = new RectF(Width / 2f - 136f * _dp, top,
                Width / 2f - 96f * _dp, top + 32f * _dp);
            _plusRect = new RectF(Width / 2f - 88f * _dp, top,
                Width / 2f - 48f * _dp, top + 32f * _dp);
            _resetRect = new RectF(Width / 2f - 40f * _dp, top,
                Width / 2f + 40f * _dp, top + 32f * _dp);
        }

        private void ClampControl(Control control)
        {
            float halfW = control.BaseWidth * control.Scale / 2f;
            float halfH = control.BaseHeight * control.Scale / 2f;
            control.CX = Math.Max(halfW + 4f, Math.Min(Width - halfW - 4f, control.CX));
            control.CY = Math.Max(halfH + 4f, Math.Min(Height - halfH - 4f, control.CY));
        }

        private void ClampAll()
        {
            foreach (Control control in _controls)
            {
                ClampControl(control);
            }
            _p1KnobX = ControlById("p1")?.CX ?? 0f;
            _p1KnobY = ControlById("p1")?.CY ?? 0f;
            _p2KnobX = ControlById("p2")?.CX ?? 0f;
            _p2KnobY = ControlById("p2")?.CY ?? 0f;
        }

        private Control ControlById(string id)
        {
            foreach (Control control in _controls)
            {
                if (control.Id == id)
                {
                    return control;
                }
            }
            return null;
        }

        protected override void OnDraw(Canvas canvas)
        {
            base.OnDraw(canvas);

            if (_editMode)
            {
                canvas.DrawColor(global::Android.Graphics.Color.Argb(35, 0, 0, 0));
            }

            foreach (Control control in _controls)
            {
                if (control.Stick)
                {
                    DrawStick(canvas, control);
                }
                else
                {
                    DrawButton(canvas, control);
                }

                if (_editMode && _selected == control)
                {
                    RectF outline = control.Bounds;
                    outline.Inset(-10f, -10f);
                    canvas.DrawRoundRect(outline, 24f, 24f, _selectedPaint);
                }
            }

            DrawTextButton(canvas, _editRect, _editMode ? "DONE" : "EDIT", _editTextPaint);
            if (_editMode)
            {
                DrawTextButton(canvas, _minusRect, "-", _editTextPaint);
                DrawTextButton(canvas, _plusRect, "+", _editTextPaint);
                DrawTextButton(canvas, _resetRect, "RESET", _editTextPaint);
                canvas.DrawText("TAP CONTROL TO SELECT  /  DRAG TO MOVE  /  +/- SIZE",
                    Width / 2f, Height - 10f * _dp, _hintPaint);
            }
        }

        private void DrawStick(Canvas canvas, Control control)
        {
            RectF b = control.Bounds;
            float radius = b.Width() / 2f;
            canvas.DrawCircle(control.CX, control.CY, radius, _basePaint);
            canvas.DrawCircle(control.CX, control.CY, radius * 0.55f, _knobPaint);

            float knobX = control.CX;
            float knobY = control.CY;
            if (!_editMode && control.Id == "p1" && _p1Pointer >= 0)
            {
                knobX = _p1KnobX;
                knobY = _p1KnobY;
            }
            else if (!_editMode && control.Id == "p2" && _p2Pointer >= 0)
            {
                knobX = _p2KnobX;
                knobY = _p2KnobY;
            }
            canvas.DrawCircle(knobX, knobY, radius * 0.38f, _knobPaint);

            _textPaint.TextSize = Math.Max(18f, 27f * control.Scale);
            canvas.DrawText(control.Label, control.CX,
                control.CY - radius - 10f * _dp, _textPaint);
        }

        private void DrawButton(Canvas canvas, Control control)
        {
            RectF b = control.Bounds;
            canvas.DrawRoundRect(b, 18f, 18f, _buttonPaint);
            canvas.DrawRoundRect(b, 18f, 18f, _buttonStroke);
            float textSize = Math.Max(18f, 26f * control.Scale);
            _textPaint.TextSize = textSize;
            float baseline = b.CenterY() - (_textPaint.Descent() + _textPaint.Ascent()) / 2f;
            canvas.DrawText(control.Label, b.CenterX(), baseline, _textPaint);
        }

        private void DrawTextButton(Canvas canvas, RectF rect, string text, Paint paint)
        {
            canvas.DrawRoundRect(rect, 16f, 16f, _buttonPaint);
            canvas.DrawRoundRect(rect, 16f, 16f, _buttonStroke);
            float baseline = rect.CenterY() - (paint.Descent() + paint.Ascent()) / 2f;
            canvas.DrawText(text, rect.CenterX(), baseline, paint);
        }

        public override bool OnTouchEvent(MotionEvent e)
        {
            switch (e.ActionMasked)
            {
                case MotionEventActions.Down:
                    return HandleDown(e.GetPointerId(0), e.GetX(), e.GetY());
                case MotionEventActions.PointerDown:
                {
                    int index = e.ActionIndex;
                    return HandleDown(e.GetPointerId(index), e.GetX(index), e.GetY(index));
                }
                case MotionEventActions.Move:
                    for (int i = 0; i < e.PointerCount; i++)
                    {
                        HandleMove(e.GetPointerId(i), e.GetX(i), e.GetY(i));
                    }
                    return true;
                case MotionEventActions.Up:
                case MotionEventActions.PointerUp:
                {
                    int index = e.ActionIndex;
                    HandleUp(e.GetPointerId(index));
                    return true;
                }
                case MotionEventActions.Cancel:
                    ReleaseAll();
                    return true;
            }
            return false;
        }

        private bool HandleDown(int pointerId, float x, float y)
        {
            if (_editRect.Contains(x, y))
            {
                ToggleEdit();
                return true;
            }

            if (_editMode)
            {
                return HandleEditDown(pointerId, x, y);
            }

            Control stick = ControlById("p1");
            if (stick != null && _p1Pointer < 0 && Hits(stick, x, y))
            {
                _p1Pointer = pointerId;
                UpdateStick(1, x, y);
                return true;
            }
            stick = ControlById("p2");
            if (stick != null && _p2Pointer < 0 && Hits(stick, x, y))
            {
                _p2Pointer = pointerId;
                UpdateStick(2, x, y);
                return true;
            }
            foreach (Control control in _controls)
            {
                if (!control.Stick && control.Bounds.Contains(x, y))
                {
                    _buttonPointers[pointerId] = control;
                    VirtualInput.SetKey(ScancodeFor(control.Id), true);
                    return true;
                }
            }
            return false;
        }

        private bool HandleEditDown(int pointerId, float x, float y)
        {
            if (_minusRect.Contains(x, y))
            {
                ResizeSelected(-0.1f);
                return true;
            }
            if (_plusRect.Contains(x, y))
            {
                ResizeSelected(0.1f);
                return true;
            }
            if (_resetRect.Contains(x, y))
            {
                ResetLayout();
                return true;
            }

            foreach (Control control in _controls)
            {
                if (Hits(control, x, y))
                {
                    _selected = control;
                    _dragging = control;
                    _dragPointer = pointerId;
                    _dragDX = x - control.CX;
                    _dragDY = y - control.CY;
                    Invalidate();
                    return true;
                }
            }
            _selected = null;
            Invalidate();
            return true;
        }

        private void HandleMove(int pointerId, float x, float y)
        {
            if (_editMode)
            {
                if (pointerId == _dragPointer && _dragging != null)
                {
                    _dragging.CX = x - _dragDX;
                    _dragging.CY = y - _dragDY;
                    ClampControl(_dragging);
                    Invalidate();
                }
                return;
            }

            if (pointerId == _p1Pointer)
            {
                UpdateStick(1, x, y);
            }
            else if (pointerId == _p2Pointer)
            {
                UpdateStick(2, x, y);
            }
        }

        private void HandleUp(int pointerId)
        {
            if (_editMode)
            {
                if (pointerId == _dragPointer)
                {
                    _dragging = null;
                    _dragPointer = -1;
                }
                return;
            }

            if (pointerId == _p1Pointer)
            {
                _p1Pointer = -1;
                VirtualInput.SetStick(1, 0f, 0f);
                Invalidate();
            }
            else if (pointerId == _p2Pointer)
            {
                _p2Pointer = -1;
                VirtualInput.SetStick(2, 0f, 0f);
                Invalidate();
            }
            if (_buttonPointers.TryGetValue(pointerId, out Control control))
            {
                VirtualInput.ReleaseDelayed(ScancodeFor(control.Id));
                _buttonPointers.Remove(pointerId);
            }
        }

        private void ReleaseAll()
        {
            _p1Pointer = -1;
            _p2Pointer = -1;
            _dragging = null;
            _dragPointer = -1;
            foreach (Control control in _buttonPointers.Values)
            {
                VirtualInput.SetKey(ScancodeFor(control.Id), false);
            }
            _buttonPointers.Clear();
            VirtualInput.SetStick(1, 0f, 0f);
            VirtualInput.SetStick(2, 0f, 0f);
            Invalidate();
        }

        private void ToggleEdit()
        {
            _editMode = !_editMode;
            _selected = null;
            _dragging = null;
            _dragPointer = -1;
            if (!_editMode)
            {
                SaveLayout();
            }
            Invalidate();
        }

        private void ResizeSelected(float delta)
        {
            if (_selected == null)
            {
                return;
            }
            _selected.Scale = Math.Max(0.55f, Math.Min(2.2f, _selected.Scale + delta));
            ClampControl(_selected);
            Invalidate();
        }

        private void UpdateStick(int player, float x, float y)
        {
            Control control = ControlById(player == 1 ? "p1" : "p2");
            if (control == null)
            {
                return;
            }
            float radius = control.Bounds.Width() / 2f;
            float dx = x - control.CX;
            float dy = y - control.CY;
            float length = (float)Math.Sqrt(dx * dx + dy * dy);
            if (length > radius && length > 0f)
            {
                dx = dx / length * radius;
                dy = dy / length * radius;
            }
            if (player == 1)
            {
                _p1KnobX = control.CX + dx;
                _p1KnobY = control.CY + dy;
            }
            else
            {
                _p2KnobX = control.CX + dx;
                _p2KnobY = control.CY + dy;
            }
            Invalidate();
            VirtualInput.SetStick(player, dx / radius, dy / radius);
        }

        private bool Hits(Control control, float x, float y)
        {
            if (control.Stick)
            {
                float radius = control.Bounds.Width() / 2f;
                return Distance(x, y, control.CX, control.CY) <= radius * 1.35f;
            }
            RectF b = control.Bounds;
            b.Inset(-12f, -12f);
            return b.Contains(x, y);
        }

        private static Sdl.SDL_Scancode ScancodeFor(string id)
        {
            switch (id)
            {
                case "menu": return Sdl.SDL_Scancode.SDL_SCANCODE_ESCAPE;
                case "jump": return Sdl.SDL_Scancode.SDL_SCANCODE_SPACE;
                case "shoot": return Sdl.SDL_Scancode.SDL_SCANCODE_H;
                case "grab": return Sdl.SDL_Scancode.SDL_SCANCODE_G;
                case "quack": return Sdl.SDL_Scancode.SDL_SCANCODE_E;
                case "ragdoll": return Sdl.SDL_Scancode.SDL_SCANCODE_F;
                case "p2jump": return Sdl.SDL_Scancode.SDL_SCANCODE_RCTRL;
                case "p2shoot": return Sdl.SDL_Scancode.SDL_SCANCODE_APOSTROPHE;
                case "p2grab": return Sdl.SDL_Scancode.SDL_SCANCODE_SEMICOLON;
                case "p2quack": return Sdl.SDL_Scancode.SDL_SCANCODE_P;
                case "p2ragdoll": return Sdl.SDL_Scancode.SDL_SCANCODE_O;
                case "p2join": return Sdl.SDL_Scancode.SDL_SCANCODE_EQUALS;
                default: return Sdl.SDL_Scancode.SDL_SCANCODE_UNKNOWN;
            }
        }

        private static float Distance(float x1, float y1, float x2, float y2)
        {
            float dx = x1 - x2;
            float dy = y1 - y2;
            return (float)Math.Sqrt(dx * dx + dy * dy);
        }
    }
}
