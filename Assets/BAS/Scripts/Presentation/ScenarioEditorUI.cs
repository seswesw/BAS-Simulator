using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using BAS.Application;
using BAS.Domain;
using BAS.Infrastructure;

namespace BAS.Presentation
{
    [RequireComponent(typeof(UIDocument))]
    public sealed class ScenarioEditorUI : ScenarioEditorView { }

    public abstract partial class ScenarioEditorView : MonoBehaviour
    {
        public StyleSheet stylesheet;
        readonly string[] sections={"Общие параметры","Окружение","Беспилотные аппараты","Датчики","Маршрут","Алгоритмы","Критерии миссии","Симуляция"};
        SimulationRunner runner;
        SimulationPanel panel;
        Button prepareButton;
        const int SimulationSection = 7;
        ScenarioManager manager;
        ScenarioStorage storage;
        Scenario S => manager.Current;
        VisualElement root, page, nav, form, status, modal, physicsInfo;
        int section;
        string message="";
        List<ValidationIssue> issues;
        protected void OnEnable()
        {
            root=GetComponent<UIDocument>().rootVisualElement;
            root.Clear();
            if (stylesheet!=null && !root.styleSheets.Contains(stylesheet)) root.styleSheets.Add(stylesheet);
            storage=new ScenarioStorage(Path.Combine(UnityEngine.Application.persistentDataPath,"Scenarios"),
                Path.Combine(UnityEngine.Application.streamingAssetsPath,"Demo"));
            runner = GetComponent<SimulationRunner>() ?? gameObject.AddComponent<SimulationRunner>();
            runner.Initialize(new ScenarioValidator(storage.Available));
            manager = DemoManager();
            root.AddToClassList("workspace");
            page=Box(root,""); page.style.flexGrow=1;
            var bar=Box(page,"toolbar"); Label(bar,"Подготовка сценария","title");
            Button(bar,"Создать",()=>Confirm(()=>{ manager.New(); ResetView(); }));
            Button(bar,"Загрузить",LoadDialog);
            Button(bar,"Сохранить",()=>{ manager.Save(); Message("Сценарий сохранён."); });
            Button(bar,"Проверить",()=>Validate(false));
            prepareButton = Button(bar,"Подготовить сценарий",()=>Validate(true));
            prepareButton.AddToClassList("primary");
            var columns=Box(page,"columns"); nav=Box(columns,"nav");
            form=Scroll(columns,"form");
            var inspector = Scroll(columns,"inspector");
            status = Box(inspector, "");
            physicsInfo = Box(inspector, "");
            root.RegisterCallback<GeometryChangedEvent>(Resize);
            runner.Engine.StateChanged += OnSimulationChange;
            section=0;
            Render(); Validate(false);
        }
        ScenarioManager DemoManager() => new ScenarioManager(storage, new ScenarioValidator(storage.Available),
            runner.Engine, DemoScenario.Create(ScenarioStorage.DemoFile));
        protected void OnDisable()
        {
            root?.UnregisterCallback<GeometryChangedEvent>(Resize);
            panel?.Dispose();
            panel = null;
            if (runner != null && runner.Engine != null)
            {
                runner.Engine.StateChanged -= OnSimulationChange;
                runner.Shutdown();
            }
        }
        void OnSimulationChange(SimulationState state)
        {
            prepareButton.SetEnabled(!runner.Engine.Active);
            Status();
        }
        void Navigate(int index)
        {
            if (section == SimulationSection && index != SimulationSection && runner.Engine.State == SimulationState.Running)
                runner.Engine.Pause();
            section = index;
            Render();
        }
        void Resize(GeometryChangedEvent e) => root.EnableInClassList("compact",e.newRect.width<850);
        static VisualElement Box(VisualElement parent,string style)
        { var element=new VisualElement(); if(style!="") element.AddToClassList(style); parent.Add(element); return element; }
        static VisualElement Scroll(VisualElement parent,string style)
        { var scroll=new ScrollView(); scroll.AddToClassList(style); parent.Add(scroll); return scroll.contentContainer; }
        static Label Label(VisualElement parent,string value,string style)
        { var label=new Label(value); label.AddToClassList(style); parent.Add(label); return label; }
        Button Button(VisualElement parent,string caption,Action action)
        {
            var button=new Button(()=>{try { action(); } catch(Exception ex) { Message("Ошибка: "+ex.Message); }}) {text=caption};
            parent.Add(button); return button;
        }
        void Message(string value) { message=value; Status(); }
        void Changed() { manager.Change(); issues=null; Message("Есть несохранённые изменения."); }
        void ResetView() { issues=null; message=""; Navigate(0); }
        void Validate(bool prepare)
        {
            issues=prepare ? manager.Prepare() : manager.Check();
            Message(issues.Count>0 ? "Исправьте отмеченные поля." : prepare ? "Сценарий подготовлен и передан в A2." : "Проверка пройдена.");
        }
        void Status()
        {
            status.Clear(); Label(status,"Состояние сценария","heading");
            Label(status,S.name,"note");
            Label(status,$"Аппаратов: {S.drones.Count}   •   Точек: {S.route.Count}","note");
            Label(status,manager.Dirty ? "Изменения не сохранены" : "Изменений нет","note");
            Label(status,message,"note");
            if (runner.Engine.Session != null)
            {
                Label(status, "Сессия · " + runner.Engine.Session.Name, "heading");
                Label(status, SimulationPanel.StateName(runner.Engine.State), "note");
                if (runner.Engine.Session.Error != null) Label(status, runner.Engine.Session.Error, "error");
                if (runner.Engine.Active) Label(status, "Перед новой подготовкой остановите испытание.", "note");
                if (section != SimulationSection) Button(status, "К управлению", () => Navigate(SimulationSection));
            }
            if (issues!=null) foreach(var i in issues) Label(status,$"{i.field} — {i.message}","error");
        }
        void Render()
        {
            panel?.Dispose();
            panel = null;
            physicsInfo.Clear();
            nav.Clear(); form.Clear();
            for(int i=0;i<sections.Length;i++)
            {
                int index=i;
                var button=Button(nav,sections[i],()=>Navigate(index));
                button.EnableInClassList("selected",section==i);
            }
            Label(form,sections[section],"heading");
            switch(section)
            {
                case 0:
                    Text(form,"Название",S.name,v=>S.name=v);
                    Text(form,"Описание миссии",S.description,v=>S.description=v,true);
                    Label(form,"ID  "+S.id,"note"); Label(form,"Создан (UTC)  "+S.created,"note");
                    modifiedLabel=Label(form,"Изменён (UTC)  "+S.modified,"note"); break;
                case 1: EnvironmentForm(); break;
                case 2: Drones(); break;
                case 3: Sensors(); break;
                case 4: Route(); break;
                case 5: Algorithms(); break;
                case 6: Criteria(); break;
                case SimulationSection:
                    panel = new SimulationPanel(form, physicsInfo, runner.Engine, () => Navigate(0), storage.Source);
                    break;
            }
            Status();
        }
        Label modifiedLabel;
        void Dialog(string title,Action<VisualElement> content)
        {
            Close(); page.SetEnabled(false); modal=Box(root,"dialog");
            Label(modal,title,"heading"); var body=new ScrollView(); modal.Add(body); content(body.contentContainer);
            Button(modal,"Отмена",Close);
        }
        void Close() { modal?.RemoveFromHierarchy(); modal=null; page.SetEnabled(true); }
        void Confirm(Action replace)
        {
            if(!manager.Dirty) { Close(); replace(); return; }
            Dialog("Сохранить изменения перед продолжением?",body=>{
                Button(body,"Сохранить и продолжить",()=>{manager.Save(); Close(); replace();});
                Button(body,"Продолжить без сохранения",()=>{Close(); replace();});
            });
        }
        void LoadDialog()
        {
            Dialog("Загрузка сценария",body=>{
                Button(body,"Тестовая миссия · пример",()=>Confirm(()=>{
                    manager=DemoManager(); ResetView();
                }));
                foreach(string id in storage.SavedIds())
                {
                    string title;
                    try { title=storage.Load(id).name; } catch(Exception) { title="Ошибка чтения"; }
                    Button(body,title+" · "+id.Substring(0,8),()=>Confirm(()=>{manager.Open(id); ResetView();}));
                }
            });
        }
        void Text(VisualElement p,string label,string initial,Action<string> set,bool multiline=false)
        {
            var f=new TextField(label){value=initial,multiline=multiline}; p.Add(f);
            f.RegisterValueChangedCallback(e=>{set(e.newValue); Changed(); if(section==0 && modifiedLabel!=null) modifiedLabel.text="Изменён (UTC)  "+S.modified;});
        }
        void Number(VisualElement p,string label,float initial,Action<float> set)
        { var f=new FloatField(label){value=initial}; p.Add(f); f.RegisterValueChangedCallback(e=>{set(e.newValue); Changed();}); }
        void Toggle(VisualElement p,string label,bool initial,Action<bool> set)
        { var f=new Toggle(label){value=initial}; p.Add(f); f.RegisterValueChangedCallback(e=>{set(e.newValue); Changed();}); }
        void Choose(VisualElement p,string label,string[] options,string initial,Action<string> set)
        {
            var f=new DropdownField(label,options.ToList(),Math.Max(0,Array.IndexOf(options,initial))); p.Add(f);
            f.RegisterValueChangedCallback(e=>{set(e.newValue); Changed();});
        }
        void Vector(VisualElement p,string label,Coordinates value,Action<Coordinates> set)
        {
            Number(p,label+" X, м",value.x,v=>{value.x=v;set(value);});
            Number(p,label+" Y, м (вертикаль)",value.y,v=>{value.y=v;set(value);});
            Number(p,label+" Z, м",value.z,v=>{value.z=v;set(value);});
        }
        void Edit(Action action) { action(); Changed(); Render(); }
    }
}
