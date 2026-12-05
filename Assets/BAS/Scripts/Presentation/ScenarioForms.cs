using System;
using BAS.Domain;
using UnityEngine.UIElements;

namespace BAS.Presentation
{
    public abstract partial class ScenarioEditorView
    {
        void EnvironmentForm()
        {
            var e=S.environment;
            Choose(form,"Каталог",Catalog.Environments,e.preset,v=>{
                e.preset=v;
                e.name=v;
                bool indoor=v==Catalog.Environments[1];
                e.size=indoor ? new Coordinates{x=60,y=20,z=40} : new Coordinates{x=100,y=100,z=100};
                e.windSpeed=0; e.windDirection=0; e.temperature=indoor ? 18 : 20;
                Render();
            });
            Text(form,"Название",e.name,v=>e.name=v);
            Vector(form,"Габарит",e.size,v=>e.size=v);
            Number(form,"Температура, °C",e.temperature,v=>e.temperature=v);
            Number(form,"Ветер, м/с",e.windSpeed,v=>e.windSpeed=v);
            Number(form,"Направление ветра, ° (0–359,99)",e.windDirection,v=>e.windDirection=v);
        }
        void Drones()
        {
            Button(form,"Добавить БАС",()=>Edit(()=>S.drones.Add(new DroneConfig())));
            foreach(var d in S.drones)
            {
                var card=Box(form,"card");
                Text(card,"Название аппарата",d.name,v=>d.name=v);
                Choose(card,"Модель",Catalog.Models,d.model,v=>d.model=v);
                Number(card,"Масса, кг",d.mass,v=>d.mass=v);
                Number(card,"Предельная скорость, м/с",d.maxSpeed,v=>d.maxSpeed=v);
                Vector(card,"Старт",d.start,v=>d.start=v);
                Button(card,"Удалить аппарат",()=>Edit(()=>S.drones.Remove(d)));
            }
        }
        void Sensors()
        {
            if(S.drones.Count==0) Label(form,"Сначала добавьте аппарат.","note");
            foreach(var d in S.drones)
            {
                var card=Box(form,"card"); Label(card,d.name,"heading");
                SensorType type=SensorType.GPS;
                var selector=new EnumField("Тип нового датчика",type); card.Add(selector);
                selector.RegisterValueChangedCallback(e=>type=(SensorType)e.newValue);
                Button(card,"Добавить датчик",()=>Edit(()=>d.sensors.Add(new SensorConfig {type=type,name=type.ToString()})));
                foreach(var sensor in d.sensors)
                {
                    var row=Box(card,"card"); Label(row,sensor.type.ToString(),"heading");
                    Text(row,"Название датчика",sensor.name,v=>sensor.name=v);
                    Toggle(row,"Включён",sensor.enabled,v=>sensor.enabled=v);
                    Number(row,"Частота, Гц",sensor.hz,v=>sensor.hz=v);
                    var index=(int)sensor.type;
                    string label=index>=0 && index<Catalog.SensorParameters.Length ? Catalog.SensorParameters[index] : "Параметр";
                    Number(row,label,sensor.parameter,v=>sensor.parameter=v);
                    Button(row,"Удалить датчик",()=>Edit(()=>d.sensors.Remove(sensor)));
                }
            }
        }
        void Route()
        {
            Button(form,"Добавить точку",()=>Edit(()=>S.AddPoint()));
            for(int i=0;i<S.route.Count;i++)
            {
                int index=i; var w=S.route[i]; var card=Box(form,"card");
                Label(card,"Точка "+w.order,"heading"); Text(card,"Название",w.name,v=>w.name=v);
                Vector(card,"Позиция",w.position,v=>w.position=v);
                Number(card,"Радиус достижения, м",w.radius,v=>w.radius=v);
                Number(card,"Целевая скорость, м/с",w.speed,v=>w.speed=v);
                var actions=Box(card,"actions");
                Button(actions,"Выше",()=>Edit(()=>S.MovePoint(index,index-1))).SetEnabled(i>0);
                Button(actions,"Ниже",()=>Edit(()=>S.MovePoint(index,index+1))).SetEnabled(i<S.route.Count-1);
                Button(actions,"Удалить точку",()=>Edit(()=>S.RemovePoint(index)));
            }
        }
        void Algorithms()
        {
            if(S.drones.Count==0) Label(form,"Сначала добавьте аппарат.","note");
            foreach(var d in S.drones)
            {
                var card=Box(form,"card"); Label(card,d.name,"heading"); var a=d.algorithm;
                Text(card,"Название алгоритма",a.name,v=>a.name=v);
                Text(card,"Версия",a.version,v=>a.version=v);
                Text(card,"Язык",a.language,v=>a.language=v);
                Label(card,"Подключённый файл: "+(string.IsNullOrEmpty(a.file)?"не выбран":a.file),"note");
                var path=new TextField("Путь к локальному исходнику"); card.Add(path);
                Button(card,"Подключить файл",()=>{
                    try
                    {
                        a.file = storage.Import(S.id,path.value);
                        a.language = a.file.EndsWith(".bas") ? "BAS Script" : "Python";
                        Changed();
                        Render();
                    }
                    catch (Exception) { Message("Не удалось импортировать исходник. Проверьте путь и расширение .py или .bas."); }
                });
                Button(card,"Редактор BAS Script",()=>OpenScript(d));
            }
        }
        void Criteria()
        {
            var c=S.criteria;
            Number(form,"Максимальная длительность, с",c.duration,v=>c.duration=v);
            Toggle(form,"Пройти все контрольные точки",c.allPoints,v=>c.allPoints=v);
            Number(form,"Допустимое отклонение, м",c.deviation,v=>c.deviation=v);
            Number(form,"Максимальная высота, м",c.ceiling,v=>c.ceiling=v);
            var count=new IntegerField("Допустимое число столкновений"){value=c.collisions}; form.Add(count);
            count.RegisterValueChangedCallback(e=>{c.collisions=e.newValue; Changed();});
        }
    }
}
