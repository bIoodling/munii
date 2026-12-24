using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace Munii;

// Original procedural controller layout illustrations. XInput slots do not identify retail hardware.
internal enum ControllerModelStyle { Generic, Elite, Elite2, DualShock4, DualSense, DualSenseEdge, SwitchPro }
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

    public ControllerModelView(ControllerModelStyle style = ControllerModelStyle.Generic)
    {
        Camera = camera;
        ClipToBounds = true;
        MinHeight = 270;
        scene.Children.Add(new AmbientLight(Color.FromRgb(105, 105, 113)));
        scene.Children.Add(new DirectionalLight(Color.FromRgb(245, 245, 255), new Vector3D(-1, -1, -2)));
        scene.Children.Add(new DirectionalLight(Color.FromRgb(115, 122, 142), new Vector3D(1, .5, 1)));
        CreateLayout(style);
        Children.Add(new ModelVisual3D { Content = scene });
        Orient();
    }

    private void CreateLayout(ControllerModelStyle style)
    {
        bool symmetrical = style is ControllerModelStyle.DualShock4 or ControllerModelStyle.DualSense or ControllerModelStyle.DualSenseEdge;
        bool white = style is ControllerModelStyle.DualSense or ControllerModelStyle.DualSenseEdge;
        bool elite = style is ControllerModelStyle.Elite or ControllerModelStyle.Elite2;
        bool edge = style == ControllerModelStyle.DualSenseEdge;
        bool switchPro = style == ControllerModelStyle.SwitchPro;
        var chassis = white ? Color.FromRgb(216, 218, 224) : Color.FromRgb(38, 41, 46);
        var grips = white ? Color.FromRgb(222, 222, 228) : Color.FromRgb(24, 26, 30);
        var face = white ? Color.FromRgb(215, 218, 225) : Color.FromRgb(52, 55, 61);
        Add("Chassis", new Point3D(0, .13, 0), symmetrical ? 2.10 : 2.04, .97, .40, chassis);
        Add("Left grip", new Point3D(-1.48, -.60, -.03), .62, 1.12, .40, grips, tilt: -19);
        Add("Right grip", new Point3D(1.48, -.60, -.03), .62, 1.12, .40, grips, tilt: 19);
        Add("Faceplate", new Point3D(0, .26, .27), 1.80, .78, .20, face);
        if (white)
            Add("Central trim", new Point3D(0, -.24, .38), .99, .59, .14, Color.FromRgb(27, 29, 36));
        if (elite || edge)
        {
            Add("Left textured grip", new Point3D(-1.62, -.62, .23), .37, .81, .13, Color.FromRgb(42, 44, 48), tilt: -19);
            Add("Right textured grip", new Point3D(1.62, -.62, .23), .37, .81, .13, Color.FromRgb(42, 44, 48), tilt: 19);
        }
        Add("Left bumper", new Point3D(-1.20, .90, .04), .67, .22, .29, Colors.DimGray, ControllerMonitor.Buttons.LeftBumper);
        Add("Right bumper", new Point3D(1.20, .90, .04), .67, .22, .29, Colors.DimGray, ControllerMonitor.Buttons.RightBumper);
        Add("Left trigger", new Point3D(-1.21, 1.02, -.28), .48, .33, .31, Colors.SlateGray, move: true);
        Add("Right trigger", new Point3D(1.21, 1.02, -.28), .48, .33, .31, Colors.SlateGray, move: true);
        double lx = symmetrical ? -.67 : -1.17, ly = symmetrical ? -.49 : .35;
        double rx = symmetrical ? .67 : .57, ry = symmetrical ? -.49 : -.40;
        var ring = elite ? Color.FromRgb(112, 114, 122) : Colors.Black;
        Add("Left stick", new Point3D(lx, ly, .51), .38, .38, .16, ring);
        Add("Left stick", new Point3D(lx, ly, .73), .31, .31, .18, Colors.DarkSlateGray, ControllerMonitor.Buttons.LeftStick, true);
        Add("Right stick", new Point3D(rx, ry, .52), .38, .38, .16, ring);
        Add("Right stick", new Point3D(rx, ry, .74), .31, .31, .18, Colors.DarkSlateGray, ControllerMonitor.Buttons.RightStick, true);
        double dx = symmetrical ? -1.19 : -.52, dy = symmetrical ? .25 : -.37;
        var pad = elite ? Color.FromRgb(120, 126, 133) : Color.FromRgb(29, 31, 34);
        Add("D-pad", new Point3D(dx, dy, .47), .38, .37, .10, pad);
        var padControl = elite ? Color.FromRgb(151, 154, 160) : Colors.DimGray;
        Add("D-pad up", new Point3D(dx, dy + .23, .58), .14, .20, .07, padControl, ControllerMonitor.Buttons.DPadUp);
        Add("D-pad down", new Point3D(dx, dy - .23, .58), .14, .20, .07, padControl, ControllerMonitor.Buttons.DPadDown);
        Add("D-pad left", new Point3D(dx - .23, dy, .58), .20, .14, .07, padControl, ControllerMonitor.Buttons.DPadLeft);
        Add("D-pad right", new Point3D(dx + .23, dy, .58), .20, .14, .07, padControl, ControllerMonitor.Buttons.DPadRight);
        var buttonA = symmetrical || switchPro ? Colors.DimGray : Color.FromRgb(38, 123, 78);
        var buttonB = symmetrical || switchPro ? Colors.DimGray : Color.FromRgb(155, 60, 67);
        var buttonX = symmetrical || switchPro ? Colors.DimGray : Color.FromRgb(62, 105, 176);
        var buttonY = symmetrical || switchPro ? Colors.DimGray : Color.FromRgb(169, 127, 44);
        Add(symmetrical ? "Cross" : switchPro ? "B" : "A", new Point3D(1.20, -.02, .54), .15, .15, .09, buttonA, ControllerMonitor.Buttons.A);
        Add(symmetrical ? "Circle" : switchPro ? "A" : "B", new Point3D(1.47, .25, .54), .15, .15, .09, buttonB, ControllerMonitor.Buttons.B);
        Add(symmetrical ? "Square" : switchPro ? "Y" : "X", new Point3D(.93, .25, .54), .15, .15, .09, buttonX, ControllerMonitor.Buttons.X);
        Add(symmetrical ? "Triangle" : switchPro ? "X" : "Y", new Point3D(1.20, .52, .54), .15, .15, .09, buttonY, ControllerMonitor.Buttons.Y);
        if (symmetrical)
        {
            Add("Touchpad", new Point3D(0, .62, .48), .53, .34, .075, Color.FromRgb(49, 52, 62));
            Add("Create or Share", new Point3D(-.66, .57, .48), .085, .12, .06, Colors.Gray);
            Add("Options", new Point3D(.66, .57, .48), .085, .12, .06, Colors.Gray);
            Add("Centre", new Point3D(0, -.09, .52), .14, .14, .07, Colors.Silver);
            if (edge)
            {
                Add("Left function control", new Point3D(-.67, -.90, .50), .14, .09, .055, Colors.Gray);
                Add("Right function control", new Point3D(.67, -.90, .50), .14, .09, .055, Colors.Gray);
            }
        }
        else
        {
            Add(switchPro ? "Minus" : "Back", new Point3D(-.25, .42, .50), .105, .066, .08, Colors.Gray, ControllerMonitor.Buttons.Back);
            Add(switchPro ? "Plus" : "Start", new Point3D(.25, .42, .50), .105, .066, .08, Colors.Gray, ControllerMonitor.Buttons.Start);
            Add("Centre", new Point3D(0, .68, .50), .16, .16, .07, Colors.Silver);
        }
        if (style == ControllerModelStyle.Elite2)
        {
            Add("Profile selector", new Point3D(0, -.11, .51), .09, .09, .055, Colors.DimGray);
            for (int i = -1; i <= 1; i++)
                Add("Profile indicator", new Point3D(i * .10, -.25, .51), .03, .03, .025, Colors.Silver);
        }
        Add("Rear housing", new Point3D(0, .08, -.34), 1.34, .56, .12, Color.FromRgb(33, 36, 39));
        if (elite || edge)
        {
            Add("Left rear paddle", new Point3D(-.78, -.09, -.5), .18, .36, .10, Colors.Silver, tilt: -14);
            Add("Right rear paddle", new Point3D(.78, -.09, -.5), .18, .36, .10, Colors.Silver, tilt: 14);
            if (elite)
            {
                Add("Left lower paddle", new Point3D(-.68, -.52, -.50), .16, .27, .09, Colors.Gray, tilt: -14);
                Add("Right lower paddle", new Point3D(.68, -.52, -.50), .16, .27, .09, Colors.Gray, tilt: 14);
                Add("Left trigger lock", new Point3D(-.86, .63, -.43), .10, .12, .065, Colors.Gray);
                Add("Right trigger lock", new Point3D(.86, .63, -.43), .10, .12, .065, Colors.Gray);
            }
        }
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
        VisualTreeHelper.HitTest(this, null, hit =>
        {
            if (hit is not RayMeshGeometry3DHitTestResult ray ||
                ray.ModelHit is not GeometryModel3D geometry || !parts.TryGetValue(geometry, out var part))
                return HitTestResultBehavior.Continue;
            PartSelected?.Invoke(part.Name);
            return HitTestResultBehavior.Stop;
        }, new PointHitTestParameters(e.GetPosition(this)));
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
