using System.Collections;
using BAS.Application;
using BAS.Domain;
using BAS.Infrastructure;
using BAS.Presentation;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace BAS.Tests
{
    public class ManualNavigationTests
    {
        SimulationRunner runner;
        SimulationEngine engine;
        ManualControlPanel controls;
        ScrollView scroll;
        Button button;
        TextField field;
        KeyCode held;
        int moves, keys, wheels;

        [UnitySetUp] public IEnumerator Setup()
        {
            moves = keys = wheels = 0;
            held = KeyCode.None;
            yield return SceneManager.LoadSceneAsync("ScenarioEditor");
            yield return null;
            runner = Object.FindAnyObjectByType<SimulationRunner>();
            engine = runner.Engine;
            Assert.True(engine.Prepare(DemoScenario.Create(ScenarioStorage.DemoFile)).Success);
            Assert.True(engine.SetProfile(PhysicsProfile.Manual).Success);
            Assert.True(engine.Start().Success);
            var root = runner.GetComponent<UIDocument>().rootVisualElement;
            scroll = new ScrollView();
            scroll.style.position = Position.Absolute;
            scroll.style.width = 320;
            scroll.style.height = 150;
            root.Add(scroll);
            button = new Button { text = "First" };
            scroll.Add(button);
            var spacer = new VisualElement();
            spacer.style.height = 600;
            spacer.style.flexShrink = 0;
            scroll.Add(spacer);
            scroll.Add(new Button { text = "Second" });
            field = new TextField();
            scroll.Add(field);
            controls = new ManualControlPanel(scroll.contentContainer, engine, key => key == held);
            controls.Refresh();
            scroll.RegisterCallback<NavigationMoveEvent>(_ => moves++, TrickleDown.TrickleDown);
            scroll.RegisterCallback<KeyDownEvent>(_ => keys++, TrickleDown.TrickleDown);
            scroll.RegisterCallback<WheelEvent>(_ => wheels++, TrickleDown.TrickleDown);
            yield return null;
            button.Focus();
            yield return null;
        }

        [UnityTearDown] public IEnumerator Cleanup()
        {
            controls?.Dispose();
            if (runner) Object.Destroy(runner.gameObject);
            yield return null;
        }

        void Move(Vector2 direction)
        {
            using var evt = NavigationMoveEvent.GetPooled(direction);
            evt.target = button;
            button.SendEvent(evt);
        }

        void Key(VisualElement target, KeyCode key)
        {
            using var evt = KeyDownEvent.GetPooled(new Event { type = EventType.KeyDown, keyCode = key });
            evt.target = target;
            target.SendEvent(evt);
        }

        [UnityTest] public IEnumerator MovementCannotScrollOrMoveFocus()
        {
            Assert.AreSame(button, button.panel.focusController.focusedElement);
            var offset = scroll.scrollOffset;
            held = KeyCode.S;
            Move(Vector2.down);
            yield return null;
            Debug.Log($"Manual navigation: focus={button.panel.focusController.focusedElement}, scroll={offset.y}->{scroll.scrollOffset.y}, moves={moves}");
            Assert.AreSame(button, button.panel.focusController.focusedElement);
            Assert.AreEqual(offset, scroll.scrollOffset);
            foreach (var pair in new[] { (KeyCode.W, Vector2.up), (KeyCode.A, Vector2.left), (KeyCode.D, Vector2.right) })
            {
                held = pair.Item1;
                Move(pair.Item2);
            }
            Assert.Zero(moves);
            foreach (var key in new[] { KeyCode.W, KeyCode.S, KeyCode.A, KeyCode.D, KeyCode.Q, KeyCode.E, KeyCode.R, KeyCode.F })
                Key(button, key);
            Assert.Zero(keys);
        }

        [Test] public void MouseAndEditingRemainAvailable()
        {
            held = KeyCode.W;
            using var wheel = WheelEvent.GetPooled(new Event { type = EventType.ScrollWheel, delta = Vector2.up });
            wheel.target = button;
            button.SendEvent(wheel);
            Assert.AreEqual(1, wheels);
            scroll.verticalScroller.value = 50;
            Assert.Greater(scroll.scrollOffset.y, 0);
            field.Focus();
            Key(field, KeyCode.W);
            Assert.AreEqual(1, keys);
            engine.PollInput();
            Assert.True(engine.Command.Neutral);
        }

        [Test] public void OtherKeysPauseProfileAndDisposalPassThrough()
        {
            int before = keys;
            Key(button, KeyCode.Tab);
            Assert.AreEqual(before + 1, keys);
            void VerifyMove()
            {
                int count = moves;
                Move(Vector2.up);
                Assert.AreEqual(count + 1, moves);
            }
            VerifyMove();
            held = KeyCode.W;
            engine.Pause();
            VerifyMove();
            engine.SetProfile(PhysicsProfile.FreeFall);
            engine.Resume();
            VerifyMove();
            engine.Pause();
            engine.SetProfile(PhysicsProfile.Manual);
            engine.Resume();
            controls.Dispose();
            VerifyMove();
        }
    }
}
