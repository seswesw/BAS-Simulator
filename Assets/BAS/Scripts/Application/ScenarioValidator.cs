using System;
using System.Collections.Generic;
using BAS.Domain;

namespace BAS.Application
{
    public enum Severity { Warning, Error }
    public class ValidationIssue
    {
        public readonly string field, message;
        public readonly Severity severity;
        public ValidationIssue(string field, string message, Severity severity = Severity.Error)
        { this.field = field; this.message = message; this.severity = severity; }
    }
    public class ScenarioValidator
    {
        readonly Func<string,string,bool> available;
        public ScenarioValidator(Func<string,string,bool> available) { this.available = available; }

        public List<ValidationIssue> Check(Scenario s)
        {
            var issues = new List<ValidationIssue>();
            var ids = new HashSet<Guid>();
            void Require(bool ok, string field, string message)
            { if (!ok) issues.Add(new ValidationIssue(field, message)); }
            void Name(string value, string field) => Require(!string.IsNullOrWhiteSpace(value), field, "Заполните поле.");
            void Id(Entity entity, string field) => Require(Guid.TryParseExact(entity.id,"N",out var id) && id != Guid.Empty && ids.Add(id), field, "Требуется уникальный GUID.");
            void Number(float value, string field, bool ok) => Require(!float.IsInfinity(value) && !float.IsNaN(value) && ok, field, "Значение вне допустимого диапазона.");
            void Position(Coordinates v, string field)
            {
                var size = s.environment?.size;
                Number(v.x, field + ".X", !size.HasValue || Math.Abs(v.x) <= size.Value.x / 2);
                Number(v.z, field + ".Z", !size.HasValue || Math.Abs(v.z) <= size.Value.z / 2);
                Number(v.y, field + ".Y", v.y >= 0 && (!size.HasValue || v.y <= size.Value.y) && (s.criteria == null || v.y <= s.criteria.ceiling));
            }
            if (s == null) { Require(false,"Сценарий","Отсутствует."); return issues; }
            Id(s,"Сценарий.ID"); Name(s.name,"Название");
            Require(s.formatVersion == 1,"Формат","Неизвестная версия.");
            var e = s.environment;
            Require(e != null,"Окружение","Выберите окружение.");
            if (e != null)
            {
                Name(e.name,"Окружение.Название");
                Require(Array.IndexOf(Catalog.Environments,e.preset)>=0,"Окружение.Каталог","Выберите вариант из каталога.");
                Number(e.size.x,"Область.X",e.size.x>0); Number(e.size.y,"Область.Y",e.size.y>0); Number(e.size.z,"Область.Z",e.size.z>0);
                Number(e.windSpeed,"Ветер.Скорость",e.windSpeed>=0); Number(e.windDirection,"Ветер.Направление",e.windDirection>=0 && e.windDirection<360);
                Number(e.temperature,"Температура",e.temperature>=-273.15f);
            }
            var c = s.criteria;
            Require(c != null,"Критерии","Заполните критерии.");
            if (c != null)
            {
                Number(c.duration,"Длительность",c.duration>0); Number(c.deviation,"Отклонение",c.deviation>=0);
                Number(c.ceiling,"Потолок",c.ceiling>0); Require(c.collisions>=0,"Столкновения","Укажите целое число от нуля.");
            }
            float limit = float.MaxValue;
            Require(s.drones?.Count>0,"Аппараты","Добавьте аппарат.");
            if (s.drones != null) for (int i=0;i<s.drones.Count;i++)
            {
                var d = s.drones[i]; string f = "БАС " + (i+1);
                if (d == null) { Require(false,f,"Отсутствует."); continue; }
                Id(d,f+".ID"); Name(d.name,f+".Название");
                Require(Array.IndexOf(Catalog.Models,d.model)>=0,f+".Модель","Выберите модель.");
                Number(d.mass,f+".Масса",d.mass>0); Number(d.maxSpeed,f+".Скорость",d.maxSpeed>0);
                limit = Math.Min(limit,d.maxSpeed); Position(d.start,f+".Старт");
                var a = d.algorithm;
                Require(a != null && available(s.id,a.file),f+".Файл","Подключите существующий файл разрешённого типа.");
                if (a != null) { Name(a.name,f+".Алгоритм"); Name(a.language,f+".Язык"); Name(a.version,f+".Версия"); }
                if (d.sensors == null) { Require(false,f+".Датчики","Список отсутствует."); continue; }
                foreach (var sensor in d.sensors)
                {
                    string p = f+".Датчик "+sensor?.name;
                    if (sensor == null) { Require(false,p,"Отсутствует."); continue; }
                    Id(sensor,p+".ID"); Name(sensor.name,p+".Название");
                    Require(Enum.IsDefined(typeof(SensorType),sensor.type),p+".Тип","Неизвестный тип.");
                    Number(sensor.hz,p+".Частота",sensor.enabled ? sensor.hz>0 : sensor.hz>=0);
                    Number(sensor.parameter,p+".Параметр",sensor.parameter>=0 &&
                        (sensor.type!=SensorType.Камера || sensor.parameter>0 && sensor.parameter<180) &&
                        (sensor.type!=SensorType.Дальномер || sensor.parameter>0));
                }
            }
            Require(s.route?.Count>0,"Маршрут","Добавьте контрольную точку.");
            if (s.route != null) for (int i=0;i<s.route.Count;i++)
            {
                var w=s.route[i]; string f="Точка "+(i+1);
                if (w==null) { Require(false,f,"Отсутствует."); continue; }
                Id(w,f+".ID"); Name(w.name,f+".Название"); Position(w.position,f);
                Require(w.order==i+1,f+".Порядок","Нарушена нумерация.");
                Number(w.radius,f+".Радиус",w.radius>0); Number(w.speed,f+".Скорость",w.speed>0 && w.speed<=limit);
            }
            return issues;
        }
    }
}
