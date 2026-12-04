using BAS.Domain;
namespace BAS.Application
{
    public static class DemoScenario
    {
        public static Scenario Create(string file)
        {
            var s=new Scenario { name="Тестовая миссия", description="Проверка четырёх контрольных точек на учебном полигоне." };
            var drone=new DroneConfig();
            drone.start.y = 5;
            drone.algorithm.file=file;
            foreach (SensorType type in new[]{SensorType.GPS,SensorType.IMU})
                drone.sensors.Add(new SensorConfig { name=type.ToString(), type=type });
            s.drones.Add(drone);
            foreach (var p in new[]{new Coordinates { y=5 },new Coordinates { x=15,y=5 },
                new Coordinates { x=15,y=5,z=15 },new Coordinates { y=5,z=15 }})
                s.AddPoint().position=p;
            return s;
        }
    }
}
