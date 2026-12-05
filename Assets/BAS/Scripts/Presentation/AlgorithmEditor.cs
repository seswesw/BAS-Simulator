using System;
using BAS.Application;
using BAS.Domain;
using UnityEngine;
using UnityEngine.UIElements;

namespace BAS.Presentation
{
    public abstract partial class ScenarioEditorView
    {
        void OpenScript(DroneConfig drone)
        {
            Close();
            page.SetEnabled(false);
            modal = Box(root,"dialog");
            modal.AddToClassList("source-dialog");
            var a = drone.algorithm;
            Label(modal,drone.name + " · " + a.name + " · " + a.language + " " + a.version,"heading").enableRichText = false;
            Label(modal,"Учебный BAS Script — не полноценный Python. Сохранение создаёт новую копию .bas.","note");
            var input = new TextField { name = "bas-source", multiline = true,
                verticalScrollerVisibility = ScrollerVisibility.Auto };
            input.AddToClassList("source-text");
            modal.Add(input);
            var font = Font.CreateDynamicFontFromOSFont(new[] { "Consolas", "Courier New" },16);
            if (font)
            {
                input.style.unityFontDefinition = FontDefinition.FromFont(font);
                input.RegisterCallback<DetachFromPanelEvent>(_ => Destroy(font));
            }
            var info = Label(modal,"","note");
            info.enableRichText = false;
            string original = "";
            try { original = storage.Source(S.id,a.file); info.text = a.file; }
            catch (Exception) { info.text = "Исходник недоступен. Проверьте UTF-8 и размер до 32 КиБ или загрузите пример."; }
            input.SetValueWithoutNotify(original);
            string pending = null;
            bool CanDiscard(string action)
            {
                if (input.value == original || pending == action) return true;
                pending = action;
                info.text = "Текст не сохранён. Повторите действие для отказа от правок — " + action;
                return false;
            }
            bool AllowQuit() => CanDiscard("выход из приложения");
            UnityEngine.Application.wantsToQuit += AllowQuit;
            modal.RegisterCallback<DetachFromPanelEvent>(_ => UnityEngine.Application.wantsToQuit -= AllowQuit);
            input.RegisterValueChangedCallback(_ => { pending = null; info.text = "Правки не сохранены"; });
            var actions = Box(modal,"actions");
            bool Check()
            {
                try { BasParser.Check(input.value); info.text = "Синтаксис BAS Script проверен. Код не запускался."; return true; }
                catch (BasError ex) { info.text = ex.Message; return false; }
            }
            void Example(bool counter)
            {
                if (!CanDiscard(counter ? "пример без датчиков" : "пример GPS")) return;
                try { input.value = storage.Example(counter); }
                catch (Exception) { info.text = "Не удалось открыть пример BAS Script"; }
            }
            Button(actions,"Загрузить пример",()=>Example(false));
            Button(actions,"Пример без датчиков",()=>Example(true));
            Button(actions,"Проверить код",()=>Check());
            Button(actions,"Сохранить код",()=>{
                if (!Check()) return;
                try { a.file = storage.SaveScript(S.id,input.value); }
                catch (Exception) { info.text = "Ошибка записи локальной копии"; return; }
                a.language = "BAS Script";
                Close();
                Changed();
                Render();
                Message("Копия .bas создана. Сохраните сценарий для записи привязки.");
            });
            Button(actions,"Отменить изменения",()=> { input.value = original; info.text = "Восстановлен исходный текст"; });
            Button(actions,"Закрыть",()=>{
                if (CanDiscard("закрытие редактора")) Close();
            });
        }
    }
}
