using System;
using BAS.Domain;
using BAS.Infrastructure;
using UnityEngine;
using UnityEngine.UIElements;

namespace BAS.Presentation
{
    // Fixed orthographic basis. Floor and silhouettes are drawn in panel coordinates.
    public sealed class DiagnosticPreview : VisualElement
    {
        SimulationSession session;
        string selected;
        readonly Vector2[] corners = new Vector2[8];
        readonly Label caption = new Label("3D  ·  +Y вверх   +X вправо вниз   +Z вправо вверх");
        public long PublishedStep { get; private set; } = -1;

        public DiagnosticPreview()
        {
            name = "preview";
            AddToClassList("preview");
            caption.AddToClassList("note");
            Add(caption);
            generateVisualContent += Draw;
            RegisterCallback<DetachFromPanelEvent>(_ => Unbind());
        }

        public void Bind(SimulationSession value, string id)
        {
            session = value;
            selected = id;
            PublishedStep = value.Steps;
            MarkDirtyRepaint();
        }

        public void Unbind()
        {
            session = null;
            selected = null;
            PublishedStep = -1;
            generateVisualContent -= Draw;
        }

        public static Vector3 Corner(DroneRuntimeState d, int index)
        {
            float half = UnityPhysicsEngine.Width(d.Model) / 2;
            var offset = new Vector3((index & 1) == 0 ? -half : half,
                (index & 2) == 0 ? 0 : UnityPhysicsEngine.Height, (index & 4) == 0 ? -half : half);
            var a = d.Orientation;
            var p = d.Position;
            return new Vector3(p.x,p.y,p.z) + Quaternion.Euler(a.x,a.y,a.z) * offset;
        }

        void Draw(MeshGenerationContext context)
        {
            if (session == null || contentRect.width < 1) return;
            try
            {
                var pen = context.painter2D;
                var center = new Vector2(contentRect.width * .5f, contentRect.height * .69f);
                float scale = Mathf.Min(contentRect.width / 14, contentRect.height / 10);
                // Keep the viewing direction fixed and widen the frame for distant objects.
                for (int i = 0; i < session.Drones.Count; i++)
                {
                    var p = session.Drones[i].Position;
                    float h = .8f*p.x + .6f*p.z;
                    float v = .3f*p.x - .4f*p.z - .8660254f*p.y;
                    scale = Mathf.Min(scale, (center.x-5)/(Mathf.Abs(h)+1));
                    scale = Mathf.Min(scale, (v < 0 ? center.y-36 : contentRect.height-center.y-5)/(Mathf.Abs(v)+1));
                }
                scale = Mathf.Max(.000001f, scale);
                Vector2 Project(Vector3 p) => center + scale * new Vector2(.8f*p.x + .6f*p.z,
                    .3f*p.x - .4f*p.z - .8660254f*p.y);
                void Line(Vector2 a, Vector2 b)
                {
                    pen.BeginPath();
                    pen.MoveTo(a);
                    pen.LineTo(b);
                    pen.Stroke();
                }
                float x = Mathf.Min(12, session.Arena.x/2), z = Mathf.Min(12, session.Arena.z/2);
                pen.lineWidth = 1;
                pen.strokeColor = new Color(.18f,.26f,.32f);
                for (int i = -12; i <= 12; i++)
                {
                    if (Mathf.Abs(i) <= x) Line(Project(new Vector3(i,0,-z)), Project(new Vector3(i,0,z)));
                    if (Mathf.Abs(i) <= z) Line(Project(new Vector3(-x,0,i)), Project(new Vector3(x,0,i)));
                }
                pen.strokeColor = Color.gray;
                Line(center, Project(Vector3.up * 4));
                for (int n = 0; n < session.Drones.Count; n++)
                {
                    var d = session.Drones[n];
                    bool active = d.Id == selected;
                    var p = d.Position;
                    var origin = Project(new Vector3(p.x,p.y,p.z));
                    if (!contentRect.Overlaps(new Rect(origin.x-25,origin.y-25,50,50))) continue;
                    pen.strokeColor = active ? new Color(.31f,.85f,.77f) : Color.HSVToRGB((.08f+n*.17f)%1, .55f, 1);
                    pen.lineWidth = 1;
                    Line(origin, Project(new Vector3(p.x,0,p.z)));
                    for (int j = 0; j < 8; j++) corners[j] = Project(Corner(d,j));
                    pen.lineWidth = active ? 2 : 1;
                    if (scale < 7) Line(origin - Vector2.right * 3, origin + Vector2.right * 3);
                    for (int j = 0; j < 8; j++)
                        for (int bit = 1; bit <= 4; bit *= 2)
                            if ((j & bit) == 0) Line(corners[j], corners[j | bit]);
                    pen.strokeColor = Color.white;
                    Line(corners[6], corners[7]);
                }
            }
            catch (Exception ex)
            {
                generateVisualContent -= Draw;
                Debug.LogWarning("Просмотр 3D недоступен. " + ex.Message);
                schedule.Execute(() => caption.text = "3D недоступен. Используйте схему X/Z.");
            }
        }
    }
}
