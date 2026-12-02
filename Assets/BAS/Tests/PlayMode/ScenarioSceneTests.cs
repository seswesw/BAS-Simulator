using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
namespace BAS.Tests
{
    public class ScenarioSceneTests
    {
        [UnityTest] public IEnumerator EditValidateAndProtectUnsavedChanges()
        {
            yield return SceneManager.LoadSceneAsync("ScenarioEditor");
            yield return null;
            var root=Object.FindAnyObjectByType<UIDocument>().rootVisualElement;
            void Click(string title)
            {
                var b=root.Query<Button>().ToList().First(x=>x.text==title);
                using(var evt=NavigationSubmitEvent.GetPooled()){evt.target=b;b.SendEvent(evt);}
            }
            bool Visible(string title)=>root.Query<Label>().ToList().Any(x=>x.text==title);
            Click("Подготовить сценарий"); Assert.IsTrue(Visible("Сценарий подготовлен и передан в A2."));
            root.Query<TextField>().ToList().First(x=>x.label=="Название").value="";
            Click("Подготовить сценарий"); Assert.IsTrue(Visible("Название — Заполните поле."));
            Click("Создать"); Assert.IsTrue(Visible("Сохранить изменения перед продолжением?"));
            Click("Отмена"); Assert.IsTrue(Visible("Изменения не сохранены"));
            Click("Создать"); Click("Продолжить без сохранения");
            Assert.AreEqual("Новый сценарий",root.Query<TextField>().ToList().First(x=>x.label=="Название").value);
            Click("Окружение");
            root.Q<DropdownField>().value="Учебный ангар";
            Assert.IsTrue(root.Query<TextField>().ToList().Any(x=>x.value=="Учебный ангар"));
            Click("Беспилотные аппараты"); Click("Добавить БАС");
            Click("Датчики"); Click("Добавить датчик");
            Assert.IsTrue(root.Query<FloatField>().ToList().Any(x=>x.label=="Частота, Гц"));
            Click("Маршрут"); Click("Добавить точку"); Click("Добавить точку"); Click("Ниже");
            Click("Алгоритмы");
            root.Query<TextField>().ToList().First(x=>x.label=="Путь к локальному исходнику").value=
                System.IO.Path.Combine(UnityEngine.Application.streamingAssetsPath,"Demo/example.py");
            Click("Подключить файл");
            Click("Критерии миссии");
            root.Q<IntegerField>().value=2;
            Click("Общие параметры");
            var scenarioId=root.Query<Label>().ToList().First(x=>x.text.StartsWith("ID  ")).text.Substring(4);
            var directory=System.IO.Path.Combine(UnityEngine.Application.persistentDataPath,"Scenarios",scenarioId);
            try
            {
                Click("Сохранить"); Assert.IsTrue(Visible("Сценарий сохранён."));
                Click("Создать"); Click("Загрузить"); Click("Новый сценарий · "+scenarioId.Substring(0,8));
                Assert.IsTrue(Visible("Сохранить изменения перед продолжением?"));
                Click("Продолжить без сохранения");
                Click("Подготовить сценарий"); Assert.IsTrue(Visible("Сценарий подготовлен и передан в A2."));
                Click("Критерии миссии"); Assert.AreEqual(2,root.Q<IntegerField>().value);
            }
            finally { if(System.IO.Directory.Exists(directory)) System.IO.Directory.Delete(directory,true); }
        }
    }
}
