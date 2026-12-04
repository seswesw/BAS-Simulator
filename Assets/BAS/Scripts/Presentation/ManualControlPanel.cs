using System;
using BAS.Application;
using BAS.Domain;
using UnityEngine;
using UnityEngine.UIElements;

namespace BAS.Presentation
{
    public sealed class ManualControlPanel : IDisposable
    {
        static readonly KeyCode[] Keys = { KeyCode.W, KeyCode.S, KeyCode.A, KeyCode.D, KeyCode.R, KeyCode.F, KeyCode.Q, KeyCode.E };
        readonly SimulationEngine engine;
        readonly Func<KeyCode, bool> heldKey;
        readonly VisualElement group = new VisualElement();
        readonly Label status = new Label { name = "axes" };
        readonly VisualElement[] pads = new VisualElement[8];
        readonly int[] pointers = new int[8];
        VisualElement eventRoot;
        int generation = -1, keyboard, screen, blockedKeys;
        bool disposed;

        public ManualControlPanel(VisualElement host, SimulationEngine engine, Func<KeyCode, bool> heldKey = null)
        {
            this.engine = engine;
            this.heldKey = heldKey ?? Input.GetKey;
            host.Add(group);
            var row = new VisualElement();
            row.AddToClassList("actions");
            group.Add(row);
            string[] labels = { "W +Z", "S −Z", "A −X", "D +X", "R +Y", "F −Y", "Q влево", "E вправо" };
            for (int i = 0; i < Keys.Length; i++)
            {
                int index = i;
                pointers[i] = -1;
                var pad = pads[i] = new Label(labels[i]) { name = "hold-" + Keys[i] };
                pad.AddToClassList("game-pad");
                row.Add(pad);
                pad.RegisterCallback<PointerDownEvent>(e =>
                {
                    Sync();
                    if (e.button != 0 || engine.Blocked != "" || pointers[index] >= 0) return;
                    pointers[index] = e.pointerId;
                    pad.CapturePointer(e.pointerId);
                    screen |= 1 << index;
                    Publish();
                    e.StopPropagation();
                });
                pad.RegisterCallback<PointerUpEvent>(e => Release(index, e.pointerId));
                pad.RegisterCallback<PointerCancelEvent>(e => Release(index, e.pointerId));
                pad.RegisterCallback<PointerCaptureOutEvent>(e => Release(index, e.pointerId));
            }
            group.Add(status);
            status.AddToClassList("note");
            var note = new Label("Удерживайте кнопки или клавиши. Оси мира, Y вверх. Без стабилизации. При отпускании действуют инерция и гравитация.");
            note.AddToClassList("note");
            group.Add(note);
            group.RegisterCallback<AttachToPanelEvent>(_ => Listen());
            Listen();
            group.RegisterCallback<DetachFromPanelEvent>(_ => Dispose());
            engine.SampleInput += Sample;
        }

        void Release(int i, int pointer)
        {
            if (pointers[i] != pointer) return;
            pointers[i] = -1;
            screen &= ~(1 << i);
            if (pads[i].HasPointerCapture(pointer)) pads[i].ReleasePointer(pointer);
            if (generation == engine.InputGeneration) Publish();
        }

        void Sync()
        {
            if (generation == engine.InputGeneration) return;
            keyboard = screen = 0;
            for (int i = 0; i < Keys.Length; i++)
            {
                if (heldKey(Keys[i])) blockedKeys |= 1 << i;
                if (pointers[i] >= 0) Release(i, pointers[i]);
            }
            generation = engine.InputGeneration;
        }

        public static VirtualCommand Combine(Guid run, string id, int keys, int buttons)
        {
            int mask = keys | buttons;
            int Bit(int i) => (mask >> i) & 1;
            return new VirtualCommand(run, id, Bit(3)-Bit(2), Bit(4)-Bit(5), Bit(0)-Bit(1), Bit(7)-Bit(6));
        }

        public static int Filter(int held, int pressed, bool editing, ref int blocked, int previous)
        {
            blocked = editing ? held : blocked & held;
            return (previous | pressed) & held & ~blocked;
        }

        void Listen()
        {
            if (disposed || eventRoot != null || group.panel == null) return;
            // Navigation can target a sibling control or the panel itself when nothing has focus.
            eventRoot = group.panel.visualTree;
            eventRoot.RegisterCallback<KeyDownEvent>(OnKey, TrickleDown.TrickleDown);
            eventRoot.RegisterCallback<NavigationMoveEvent>(OnMove, TrickleDown.TrickleDown);
        }

        static bool Editing(VisualElement focus)
        {
            for (; focus != null; focus = focus.parent)
                if (focus is TextField || focus is FloatField || focus is IntegerField || focus is DoubleField ||
                    focus.ClassListContains("unity-base-text-field")) return true;
            return false;
        }

        bool EditingField => Editing(group.panel?.focusController.focusedElement as VisualElement);

        bool OwnsInput(EventBase evt) => !disposed && engine.Blocked == "" && !EditingField &&
            !Editing(evt.target as VisualElement);

        void Consume(EventBase evt)
        {
            // The panel's focus controller still processes a stopped event unless explicitly told to ignore it.
            eventRoot.panel.focusController.IgnoreEvent(evt);
            evt.StopImmediatePropagation();
        }

        void OnKey(KeyDownEvent evt)
        {
            if (Array.IndexOf(Keys, evt.keyCode) >= 0 && OwnsInput(evt)) Consume(evt);
        }

        void OnMove(NavigationMoveEvent evt)
        {
            // Legacy Horizontal/Vertical also generate standalone repeats, independent of KeyDown.
            if (!OwnsInput(evt)) return;
            var key = evt.direction switch
            {
                NavigationMoveEvent.Direction.Up => KeyCode.W,
                NavigationMoveEvent.Direction.Down => KeyCode.S,
                NavigationMoveEvent.Direction.Left => KeyCode.A,
                NavigationMoveEvent.Direction.Right => KeyCode.D,
                _ => KeyCode.None
            };
            if (key != KeyCode.None && heldKey(key)) Consume(evt);
        }

        void Sample()
        {
            Sync();
            if (engine.Blocked != "" || group.panel == null) return;
            bool editing = EditingField;
            int held = 0, pressed = 0;
            for (int i = 0; i < Keys.Length; i++)
            {
                // A capture cancelled before dispatch may have no CaptureOut event.
                if (pointers[i] >= 0 && !pads[i].HasPointerCapture(pointers[i])) Release(i, pointers[i]);
                if (heldKey(Keys[i])) held |= 1 << i;
                if (Input.GetKeyDown(Keys[i])) pressed |= 1 << i;
            }
            keyboard = Filter(held, pressed, editing, ref blockedKeys, keyboard);
            Publish();
        }

        void Publish()
        {
            if (!disposed && engine.Blocked == "")
                engine.Submit(Combine(engine.Session.RunId, engine.SelectedId, keyboard, screen));
        }

        public void Refresh()
        {
            Sync();
            bool manual = engine.Session?.Profile == PhysicsProfile.Manual;
            group.style.display = manual ? DisplayStyle.Flex : DisplayStyle.None;
            if (!manual) return;
            var c = engine.Command;
            status.text = (engine.Blocked == "" ? "Ввод активен" : engine.Blocked) +
                $"   X {c.X:F2}   Y {c.Y:F2}   Z {c.Z:F2}   Поворот {c.Turn:F2}";
            for (int i = 0; i < pads.Length; i++)
            {
                pads[i].SetEnabled(engine.Blocked == "");
                pads[i].EnableInClassList("held", ((keyboard | screen) & (1 << i)) != 0);
            }
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            if (eventRoot != null)
            {
                eventRoot.UnregisterCallback<KeyDownEvent>(OnKey, TrickleDown.TrickleDown);
                eventRoot.UnregisterCallback<NavigationMoveEvent>(OnMove, TrickleDown.TrickleDown);
                eventRoot = null;
            }
            engine.SampleInput -= Sample;
            engine.ClearInput();
            Sync();
        }
    }
}
