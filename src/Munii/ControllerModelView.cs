using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace Munii;

// Original procedural gamepad geometry. XInput slots do not identify an exact retail model.
internal sealed class ControllerModelView : Viewport3D
{
    private sealed record Part(string Name, GeometryModel3D Model, Color Color,
        ControllerMonitor.Buttons Button, TranslateTransform3D? Movement);

    private readonly Dictionary<GeometryModel3D, Part> parts = new();
    private readonly PerspectiveCamera camera = new() { FieldOfView = 43 };
    private readonly Model3DGroup scene = new();
    private double yaw, pitch = 10, distance = 8;
    private Point initial, previous;
    private bool dragging, moved;
    public event Action<string>? PartSelected;

    public ControllerModelView()
    {
        Camera = camera;
        ClipToBounds = true;
        MinHeight = 270;
        scene.Children.Add(new AmbientLight(Color.FromRgb(105, 105, 113)));
        scene.Children.Add(new DirectionalLight(Color.FromRgb(245, 245, 255), new Vector3D(-1, -1, -2)));
        scene.Children.Add(new DirectionalLight(Color.FromRgb(115, 122, 142), new Vector3D(1, .5, 1)));
        Add("Chassis", new Point3D(0, .12, 0), 2.04, .97, .40, Color.FromRgb(38, 41, 46));
        Add("Left grip", new Point3D(-1.48, -.60, -.03), .62, 1.12, .40, Color.FromRgb(24, 26, 30), tilt: -19);
        Add("Right grip", new Point3D(1.48, -.60, -.03), .62, 1.12, .40, Color.FromRgb(24, 26, 30), tilt: 19);
        Add("Faceplate", new Point3D(0, .26, .27), 1.80, .78, .20, Color.FromRgb(52, 55, 61));
        Add("Left bumper", new Point3D(-1.20, .90, .04), .67, .22, .29, Colors.DimGray, ControllerMonitor.Buttons.LeftBumper);
        Add("Right bumper", new Point3D(1.20, .90, .04), .67, .22, .29, Colors.DimGray, ControllerMonitor.Buttons.RightBumper);
        Add("Left trigger", new Point3D(-1.21, 1.02, -.28), .48, .33, .31, Colors.SlateGray, move: true);
        Add("Right trigger", new Point3D(1.21, 1.02, -.28), .48, .33, .31, Colors.SlateGray, move: true);
        Add("Left stick", new Point3D(-1.17, .35, .51), .38, .38, .16, Colors.Black);
        Add("Left stick", new Point3D(-1.17, .35, .73), .31, .31, .18, Colors.DarkSlateGray, ControllerMonitor.Buttons.LeftStick, true);
        Add("Right stick", new Point3D(.57, -.40, .52), .38, .38, .16, Colors.Black);
        Add("Right stick", new Point3D(.57, -.40, .74), .31, .31, .18, Colors.DarkSlateGray, ControllerMonitor.Buttons.RightStick, true);
        Add("D-pad", new Point3D(-.52, -.37, .47), .38, .37, .10, Color.FromRgb(29, 31, 34));
        Add("D-pad up", new Point3D(-.52, -.14, .58), .14, .20, .07, Colors.DimGray, ControllerMonitor.Buttons.DPadUp);
        Add("D-pad down", new Point3D(-.52, -.60, .58), .14, .20, .07, Colors.DimGray, ControllerMonitor.Buttons.DPadDown);
        Add("D-pad left", new Point3D(-.75, -.37, .58), .20, .14, .07, Colors.DimGray, ControllerMonitor.Buttons.DPadLeft);
        Add("D-pad right", new Point3D(-.29, -.37, .58), .20, .14, .07, Colors.DimGray, ControllerMonitor.Buttons.DPadRight);
        Add("A", new Point3D(1.20, -.02, .54), .15, .15, .09, Color.FromRgb(38, 123, 78), ControllerMonitor.Buttons.A);
        Add("B", new Point3D(1.47, .25, .54), .15, .15, .09, Color.FromRgb(155, 60, 67), ControllerMonitor.Buttons.B);
        Add("X", new Point3D(.93, .25, .54), .15, .15, .09, Color.FromRgb(62, 105, 176), ControllerMonitor.Buttons.X);
        Add("Y", new Point3D(1.20, .52, .54), .15, .15, .09, Color.FromRgb(169, 127, 44), ControllerMonitor.Buttons.Y);
        Add("Back", new Point3D(-.25, .42, .50), .105, .066, .08, Colors.Gray, ControllerMonitor.Buttons.Back);
        Add("Start", new Point3D(.25, .42, .50), .105, .066, .08, Colors.Gray, ControllerMonitor.Buttons.Start);
        Add("Centre", new Point3D(0, .68, .50), .16, .16, .07, Colors.Silver);
        Add("Rear housing", new Point3D(0, .08, -.34), 1.34, .56, .12, Color.FromRgb(33, 36, 39));
        Children.Add(new ModelVisual3D { Content = scene });
        Orient();
    }

    private void Add(string name, Point3D centre, double rx, double ry, double rz, Color color,
        ControllerMonitor.Buttons button = 0, bool move = false, double tilt = 0)
    {
        var mesh = Ellipsoid(centre, rx, ry, rz);
        var material = new DiffuseMaterial(new SolidColorBrush(color));
        var model = new GeometryModel3D(mesh, material) { BackMaterial = material };
        var transforms = new Transform3DGroup();
        if (tilt != 0)
            transforms.Children.Add(new RotateTransform3D(new AxisAngleRotation3D(new Vector3D(0, 0, 1), tilt), centre));
        var translation = move ? new TranslateTransform3D() : null;
        if (translation is not null) transforms.Children.Add(translation);
        model.Transform = transforms;
        scene.Children.Add(model);
        parts.Add(model, new Part(name, model, color, button, translation));
    }

    private static MeshGeometry3D Ellipsoid(Point3D centre, double rx, double ry, double rz)
    {
        const int segments = 32, rings = 16;
        var mesh = new MeshGeometry3D();
        for (int row = 0; row <= rings; row++)
        {
            double t = row * Math.PI / rings;
            for (int col = 0; col <= segments; col++)
            {
                double p = col * 2 * Math.PI / segments;
                double x = Math.Sin(t) * Math.Cos(p), y = Math.Cos(t), z = Math.Sin(t) * Math.Sin(p);
                mesh.Positions.Add(centre + new Vector3D(rx * x, ry * y, rz * z));
                var normal = new Vector3D(x / rx, y / ry, z / rz);
                normal.Normalize();
                mesh.Normals.Add(normal);
            }
        }
        for (int row = 0; row < rings; row++)
            for (int col = 0; col < segments; col++)
            {
                int a = row * (segments + 1) + col, b = a + segments + 1;
                mesh.TriangleIndices.Add(a); mesh.TriangleIndices.Add(a + 1); mesh.TriangleIndices.Add(b);
                mesh.TriangleIndices.Add(a + 1); mesh.TriangleIndices.Add(b + 1); mesh.TriangleIndices.Add(b);
            }
        mesh.Freeze();
        return mesh;
    }

    public void Front() { yaw = 0; pitch = 10; Orient(); }
    public void Rear() { yaw = 180; pitch = 10; Orient(); }

    private void Orient()
    {
        double y = yaw * Math.PI / 180, p = pitch * Math.PI / 180;
        var offset = new Vector3D(Math.Sin(y) * Math.Cos(p), Math.Sin(p), Math.Cos(y) * Math.Cos(p)) * distance;
        camera.Position = new Point3D(0, 0, 0) + offset;
        camera.LookDirection = -offset;
        camera.UpDirection = new Vector3D(0, 1, 0);
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        initial = previous = e.GetPosition(this);
        dragging = CaptureMouse();
        moved = false;
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (!dragging) return;
        var point = e.GetPosition(this);
        if ((point - initial).Length > 4) moved = true;
        if (moved)
        {
            yaw += (point.X - previous.X) * .6;
            pitch = Math.Clamp(pitch - (point.Y - previous.Y) * .6, -85, 85);
            Orient();
        }
        previous = point;
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        bool select = dragging && !moved;
        dragging = false;
        ReleaseMouseCapture();
        if (!select) return;
        var hit = VisualTreeHelper.HitTest(this, e.GetPosition(this)) as RayMeshGeometry3DHitTestResult;
        if (hit?.ModelHit is GeometryModel3D geometry && parts.TryGetValue(geometry, out var part))
            PartSelected?.Invoke(part.Name);
        e.Handled = true;
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        dragging = false;
        base.OnLostMouseCapture(e);
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        distance = Math.Clamp(distance - e.Delta / 120d * .6, 4.5, 14);
        Orient();
        e.Handled = true;
    }

    public void Update(ControllerMonitor.State? state)
    {
        var raw = state.GetValueOrDefault();
        var left = ControllerMonitor.Normalize(raw.LeftX, raw.LeftY, 0);
        var right = ControllerMonitor.Normalize(raw.RightX, raw.RightY, 0);
        foreach (var part in parts.Values)
        {
            bool active = part.Button != 0 && (raw.Pressed & part.Button) != 0;
            if (part.Name == "Left trigger") active = raw.LeftTrigger > 0;
            if (part.Name == "Right trigger") active = raw.RightTrigger > 0;
            var brush = (SolidColorBrush)((DiffuseMaterial)part.Model.Material).Brush;
            var color = active ? Color.FromRgb(240, 240, 255) : part.Color;
            if (brush.Color != color) brush.Color = color;
            if (part.Movement is not { } movement) continue;
            switch (part.Name)
            {
                case "Left stick":
                    movement.OffsetX = left.X * .13; movement.OffsetY = left.Y * .13; break;
                case "Right stick":
                    movement.OffsetX = right.X * .13; movement.OffsetY = right.Y * .13; break;
                case "Left trigger": movement.OffsetY = -raw.LeftTrigger / 255d * .12; break;
                case "Right trigger": movement.OffsetY = -raw.RightTrigger / 255d * .12; break;
            }
        }
    }
}
