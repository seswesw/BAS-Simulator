using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using BAS.Domain;
using BAS.Presentation;

namespace BAS.Tests
{
    public class SimulationPanelTests
    {
        VisualElement root;
        Button Find(string title) => root.Query<Button>().ToList().First(b => b.text == title);
        void Click(string title)
        {
            var button = Find(title);
            Assert.IsTrue(button.enabledInHierarchy, title);
            using var evt = NavigationSubmitEvent.GetPooled();
            evt.target = button;
            button.SendEvent(evt);
        }
        bool Shows(string text) => root.Query<Label>().ToList().Any(l => l.text?.Contains(text) == true);

        [UnityTest] public IEnumerator ControlsAndLifecycle()
        {
            yield return SceneManager.LoadSceneAsync("ScenarioEditor");
            yield return null;
            root = Object.FindAnyObjectByType<UIDocument>().rootVisualElement;
            var engine = Object.FindAnyObjectByType<SimulationRunner>().Engine;
            Click("Симуляция");
            Assert.IsFalse(Find("Пуск").enabledInHierarchy);
            Click("Подготовить сценарий");
            Assert.IsTrue(Shows("Готово к запуску"));
            Click("Пуск");
            Assert.IsFalse(Find("Один шаг").enabledInHierarchy);
            Assert.IsFalse(Find("Подготовить сценарий").enabledInHierarchy);
            yield return null;
            Click("Пауза");
            Assert.IsTrue(Shows("Пауза"));
            var before = engine.Session.Steps;
            Click("Один шаг");
            Assert.AreEqual(before+1, engine.Session.Steps);
            Assert.IsTrue(Shows("Шаги " + (before+1)));
            root.Q<DropdownField>().index = 4;
            Assert.AreEqual(4, engine.Session.Speed);
            Click("Продолжить");
            Click("Вернуться в редактор");
            Assert.AreEqual(SimulationState.Paused, engine.State);
            Click("Симуляция");
            Click("Стоп");
            Assert.IsTrue(Shows("Остановлено"));
            var id = engine.Session.RunId;
            Click("Перезапуск");
            Assert.AreNotEqual(id, engine.Session.RunId);
            Click("Стоп"); Click("Сброс");
            Assert.AreEqual(0, engine.Session.Steps);
            Click("Вернуться в редактор");
            root.Query<TextField>().ToList().First(f=>f.label=="Название").value = "";
            Click("Подготовить сценарий");
            Assert.IsTrue(Shows("Название — Заполните поле."));
            Click("Симуляция"); Click("Пуск");
            Object.Destroy(Object.FindAnyObjectByType<ScenarioEditorUI>().gameObject);
            yield return null;
            Assert.AreEqual(StopReason.Disposed, engine.Session.Reason);
        }
    }
}
