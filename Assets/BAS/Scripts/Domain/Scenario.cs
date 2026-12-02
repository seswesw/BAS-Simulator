using System;
using System.Collections.Generic;

namespace BAS.Domain
{
    [Serializable] public class Entity
    {
        public string id = Guid.NewGuid().ToString("N");
        public string name = "";
    }

    [Serializable] public class Scenario : Entity
    {
        public int formatVersion = 1;
        public string description = "";
        public string created = DateTime.UtcNow.ToString("O");
        public string modified;
        public EnvironmentConfig environment = new EnvironmentConfig();
        public List<DroneConfig> drones = new List<DroneConfig>();
        public List<Waypoint> route = new List<Waypoint>();
        public MissionCriteria criteria = new MissionCriteria();
        public Scenario() { modified = created; name = "Новый сценарий"; }

        public Waypoint AddPoint()
        {
            var point = new Waypoint { order = route.Count + 1, name = "Точка " + (route.Count + 1) };
            route.Add(point);
            return point;
        }

        public void MovePoint(int from, int to)
        {
            var point = route[from];
            route.RemoveAt(from);
            route.Insert(to, point);
            Renumber();
        }

        public void RemovePoint(int index) { route.RemoveAt(index); Renumber(); }
        void Renumber() { for (int i = 0; i < route.Count; i++) route[i].order = i + 1; }
    }

    [Serializable] public struct Coordinates { public float x, y, z; }
    [Serializable] public class DroneConfig : Entity
    {
        public string model = Catalog.Models[0];
        public Coordinates start;
        public float mass = 1, maxSpeed = 10;
        public List<SensorConfig> sensors = new List<SensorConfig>();
        public AlgorithmConfig algorithm = new AlgorithmConfig();
        public DroneConfig() { name = "Квадрокоптер"; }
    }
    public enum SensorType { GPS, IMU, Камера, Дальномер }
    [Serializable] public class SensorConfig : Entity
    {
        public SensorType type;
        public bool enabled = true;
        public float hz = 10, parameter = 1;
    }
    [Serializable] public class AlgorithmConfig
    {
        public string name = "Алгоритм управления", version = "1.0", language = "Python", file = "";
    }
    [Serializable] public class EnvironmentConfig
    {
        public string preset = Catalog.Environments[0], name = Catalog.Environments[0];
        public Coordinates size = new Coordinates { x = 100, y = 100, z = 100 };
        public float windSpeed, windDirection, temperature = 20;
    }
    [Serializable] public class Waypoint : Entity
    {
        public int order;
        public Coordinates position;
        public float radius = 1, speed = 3;
    }
    [Serializable] public class MissionCriteria
    {
        public float duration = 300, deviation = 5, ceiling = 80;
        public bool allPoints = true;
        public int collisions;
    }
    public static class Catalog
    {
        public static readonly string[] Models = { "Учебный квадрокоптер", "Учебный гексакоптер" };
        public static readonly string[] Environments = { "Тестовый полигон", "Учебный ангар" };
        public static readonly string[] SensorParameters = { "Погрешность, м", "Шум ускорения, м/с²", "Угол обзора, °", "Дальность, м" };
    }
}
