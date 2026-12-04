using System;
using System.Collections.Generic;
using BAS.Application;
using BAS.Domain;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace BAS.Infrastructure
{
    public sealed class UnityPhysicsEngine : IPhysicsEngine, IPhysicsDiagnostics, IVirtualPhysics
    {
        public const string ScenePrefix = "BAS_Physics_";
        public const float Height = .2f;
        readonly List<Body> bodies = new List<Body>();
        readonly List<string> contacts = new List<string>();
        readonly int thread = Environment.CurrentManagedThreadId;
        Scene scene;
        PhysicsScene world;
        BoxCollider floor;
        bool disposed;
        public PhysicsProfile Profile { get; set; }
        public IReadOnlyList<string> ContactBeginnings => contacts;
        public long SimulationCount { get; private set; }

        sealed class Body
        {
            public Rigidbody Rigid;
            public BoxCollider Shape;
            public PhysicsContactObserver Observer;
            public DroneRuntimeState State;
            public Vector3 Position, Angles, Velocity, Angular;
        }

        static Vector3 Vector(Coordinates p) => new Vector3(p.x, p.y, p.z);
        static Coordinates Data(Vector3 p) => new Coordinates { x = p.x, y = p.y, z = p.z };
        static bool Finite(Vector3 v) => float.IsFinite(v.x) && float.IsFinite(v.y) && float.IsFinite(v.z);

        public static float Width(string model)
        {
            if (model == Catalog.Models[0]) return .6f;
            if (model == Catalog.Models[1]) return .8f;
            return 0;
        }

        public static string Validate(Scenario scenario)
        {
            if (scenario?.environment == null || scenario.drones == null || scenario.drones.Count == 0)
                return "Для физики нужны арена и хотя бы один аппарат.";
            var size = Vector(scenario.environment.size);
            if (!Finite(size) || size.x <= 0 || size.y <= 0 || size.z <= 0 || Mathf.Max(size.x, Mathf.Max(size.y, size.z)) > 100000)
                return "Недопустимый размер арены (максимум 100 000 м).";
            for (int i = 0; i < scenario.drones.Count; i++)
            {
                var d = scenario.drones[i];
                if (d == null || Width(d.model) == 0) return $"БАС {i+1}: неизвестная физическая модель.";
                if (!float.IsFinite(d.mass) || d.mass < .001f || d.mass > 10000)
                    return $"БАС {i+1}: масса за пределами учебного диапазона 0,001–10 000 кг.";
                var p = Vector(d.start);
                var width = Width(d.model);
                if (!Finite(p) || p.y < 0 || p.y + Height > size.y ||
                    Mathf.Abs(p.x) + width/2 > size.x/2 || Mathf.Abs(p.z) + width/2 > size.z/2)
                    return $"БАС {i+1}: корпус выходит за границы стартовой области.";
                for (int j = 0; j < i; j++)
                {
                    var other = scenario.drones[j];
                    var delta = p - Vector(other.start);
                    float distance = (width + Width(other.model))/2;
                    if (d.id == other.id) return "Повторяющийся ID аппарата.";
                    if (Mathf.Abs(delta.y) < Height && Mathf.Abs(delta.x) < distance && Mathf.Abs(delta.z) < distance)
                        return $"Пересекаются корпуса БАС {j+1} и {i+1}. Измените стартовые координаты.";
                }
            }
            return null;
        }

        void MainThread()
        {
            if (Environment.CurrentManagedThreadId != thread)
                throw new InvalidOperationException("Физическая сессия доступна только из потока создания.");
        }

        GameObject CreateObject(string name, Vector3 position)
        {
            var obj = new GameObject(name);
            try
            {
                SceneManager.MoveGameObjectToScene(obj, scene);
                obj.transform.position = position;
                return obj;
            }
            catch
            {
                UnityEngine.Object.Destroy(obj);
                throw;
            }
        }

        public void Initialize(Scenario configuration, IReadOnlyList<DroneRuntimeState> drones)
        {
            MainThread();
            if (disposed || scene.IsValid()) throw new InvalidOperationException("Модуль уже использован.");
            var error = Validate(configuration);
            if (error != null) throw new ArgumentException(error);
            if (drones == null || drones.Count != configuration.drones.Count)
                throw new ArgumentException("Список физических тел не соответствует сессии.");
            try
            {
                scene = SceneManager.CreateScene(ScenePrefix + Guid.NewGuid().ToString("N"),
                    new CreateSceneParameters(LocalPhysicsMode.Physics3D));
                world = scene.GetPhysicsScene();
                CheckWorld();
                var size = configuration.environment.size;
                floor = CreateObject("Пол", Vector3.down * .5f).AddComponent<BoxCollider>();
                floor.size = new Vector3(size.x, 1, size.z);
                for (int i = 0; i < drones.Count; i++)
                {
                    var config = configuration.drones[i];
                    if (drones[i]?.Id != config.id) throw new ArgumentException("Несовпадение ID физического тела.");
                    var obj = CreateObject(config.id, Vector(config.start));
                    var shape = obj.AddComponent<BoxCollider>();
                    float width = Width(config.model);
                    shape.size = new Vector3(width, Height, width);
                    shape.center = Vector3.up * (Height / 2);
                    var rigid = obj.AddComponent<Rigidbody>();
                    rigid.mass = config.mass;
                    rigid.useGravity = true;
                    rigid.linearDamping = .05f;
                    rigid.angularDamping = .15f;
                    rigid.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
                    var observer = obj.AddComponent<PhysicsContactObserver>();
                    observer.Beginnings = contacts;
                    observer.Floor = floor;
                    bodies.Add(new Body { Rigid = rigid, Shape = shape, Observer = observer, State = drones[i] });
                }
                SimulationCount = 0;
            }
            catch
            {
                Reset();
                throw;
            }
        }

        void CheckWorld()
        {
            if (disposed || !scene.IsValid() || !scene.isLoaded || !world.IsValid() || world.Equals(Physics.defaultPhysicsScene))
                throw new InvalidOperationException("Локальная физическая сцена недоступна.");
        }

        VirtualCommand command;
        void IVirtualPhysics.SetCommand(VirtualCommand value) => command = value;

        void Apply(Body body)
        {
            if (Profile == PhysicsProfile.Manual)
            {
                if (command.Id == body.State.Id && !command.Neutral)
                {
                    body.Rigid.AddForce(new Vector3(command.X * 6, command.Y * 16, command.Z * 6), ForceMode.Acceleration);
                    body.Rigid.AddTorque(Vector3.up * (command.Turn * 4), ForceMode.Acceleration);
                }
                return;
            }
            if (Profile == PhysicsProfile.FreeFall) return;
            var rigid = body.Rigid;
            float offset = body.Shape.size.x * .35f;
            float force = rigid.mass * Physics.gravity.magnitude * .25f;
            if (!float.IsFinite(force)) throw new InvalidOperationException("Некорректная сила.");
            var rotation = rigid.rotation;
            var direction = rotation * Vector3.up;
            var center = rigid.worldCenterOfMass;
            for (int x = -1; x <= 1; x += 2)
            for (int z = -1; z <= 1; z += 2)
            {
                float weight = Profile == PhysicsProfile.Asymmetric ? 1 + .15f*x : 1;
                var point = center + rotation * new Vector3(offset*x, 0, offset*z);
                rigid.AddForceAtPosition(direction * (force * weight), point, ForceMode.Force);
            }
        }

        public void Step(double seconds)
        {
            MainThread();
            CheckWorld();
            if (!(seconds > 0) || seconds > 1 || (float)seconds == 0) throw new ArgumentOutOfRangeException(nameof(seconds));
            if (!floor || !floor.enabled || !floor.gameObject.activeInHierarchy || floor.gameObject.scene != scene)
                throw new InvalidOperationException("Потерян пол физической сцены.");
            contacts.Clear();
            foreach (var body in bodies)
            {
                if (!body.Rigid || !body.Shape || !body.Observer || !body.Shape.enabled || body.Rigid.isKinematic ||
                    !body.Rigid.gameObject.activeInHierarchy || body.Rigid.gameObject.scene != scene)
                    throw new InvalidOperationException("Недоступно физическое тело " + body.State.Id);
                Apply(body);
            }

            world.Simulate((float)seconds);
            SimulationCount++;
            // Validate the entire solver frame before publishing any individual body.
            foreach (var body in bodies)
            {
                var rigid = body.Rigid;
                body.Position = rigid.position;
                body.Angles = rigid.rotation.eulerAngles;
                body.Velocity = rigid.linearVelocity;
                body.Angular = rigid.angularVelocity;
                if (!Finite(body.Position) || !Finite(body.Angles) || !Finite(body.Velocity) || !Finite(body.Angular))
                    throw new InvalidOperationException("Нечисловое состояние БАС " + body.State.Id);
            }
            foreach (var body in bodies)
            {
                var state = body.State;
                state.Position = Data(body.Position);
                state.Orientation = Data(body.Angles);
                state.LinearVelocity = Data(body.Velocity);
                state.AngularVelocity = Data(body.Angular);
                state.Contacts = body.Observer.Count;
                state.OnGround = body.Observer.OnGround;
            }
        }

        public void Reset()
        {
            MainThread();
            var previous = scene;
            scene = default;
            world = default;
            bodies.Clear();
            contacts.Clear();
            floor = null;
            if (!previous.IsValid() || !previous.isLoaded) return;
            foreach (var obj in previous.GetRootGameObjects()) obj.SetActive(false);
            if (SceneManager.sceneCount > 1) SceneManager.UnloadSceneAsync(previous);
        }

        public void Dispose()
        {
            if (disposed) return;
            Reset();
            disposed = true;
        }
    }
}
