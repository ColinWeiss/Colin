namespace Colin.Core.Common
{
  public class Camera
  {
    public Matrix View;

    public Matrix Projection;

    public Vector2 Translate;

    public Vector2 Position;
    public Vector2 PositionLast;
    public Vector2 TargetPosition;

    public float Rotation;
    public float RotationVelocity;
    public float TargetRotation;

    public static float GlobalMinimalZoom => 0.5f;
    public float MinimalZoom => GlobalMinimalZoom;
    public Vector2 Zoom;
    public Vector2 ZoomVelocity;
    public Vector2 TargetZoom;

    public bool Trace = true;

    public Vector2 Amount;

    public Vector2 Velocity;

    public bool Enable { get; set; }

    /// <summary>
    /// 换算坐标时是否始终使用相机自身的 Width/Height 作为视口.
    /// <br>界面相机需要开启: 渲染 Canvas 时 GraphicsDevice.Viewport 是画布尺寸, 不是窗口尺寸.</br>
    /// </summary>
    public bool UseOwnViewport { get; set; }

    public Scene Scene { get; set; }

    public Matrix Transform => View * Projection;

    private int _width;
    public int Width => _width;
    public void SetWidth(int width) => _width = width;

    private int _height;
    public int Height => _height;
    public void SetHeight(int hegith) => _height = hegith;

    public Point Size => new Point(Width, Height);
    public Vector2 SizeF => new Vector2(Width, Height);

    public void DoInitialize(int width, int height)
    {
      _width = width;
      _height = height;
      Projection = Matrix.CreateOrthographicOffCenter(0f, width, height, 0f, 0f, 1f);
      View = Matrix.Identity;
      Translate = CoreInfo.ViewCenter;
      Zoom = Vector2.One;
      TargetZoom = Vector2.One;
      ResetCamera();
    }

    public void DoUpdate(GameTime time)
    {
      if (Trace)
      {
        Velocity = (TargetPosition - Position) * 0.1f;
        ZoomVelocity = (TargetZoom - Zoom) * 0.1f;
        RotationVelocity = (TargetRotation - Rotation) * 0.1f;
        if (Vector2.Distance(TargetPosition, Position) < 0.1f)
          Position = TargetPosition;
        if (Math.Abs(Rotation - RotationVelocity) < 0.007f)
          Rotation = RotationVelocity;
      }
      Zoom += ZoomVelocity;
      Rotation += RotationVelocity;
      PositionLast = Position;
      Position += Velocity + Amount;
      Amount = Vector2.Zero;
      SetView();
    }
    public void MoveCamera(Vector2 amount)
    {
      Amount += amount;
      TargetPosition = Position + amount;
    }

    public void RotateCamera(float amount)
    {
      Rotation += amount;
    }

    public void ResetCamera()
    {
      _width = CoreInfo.ViewWidth;
      _height = CoreInfo.ViewHeight;
      Rotation = 0f;
      // Zoom = Vector2.One;
      SetView();
    }

    private void SetView()
    {
      Matrix matRotation = Matrix.CreateRotationZ(Rotation);
      Matrix matZoom = Matrix.CreateScale(Zoom.X, Zoom.Y, 1f);
      Vector3 trCenter = new Vector3(Translate, 0f);
      Vector3 translateBody = new Vector3(-Position, 0f);
      View =
          Matrix.CreateTranslation(translateBody) *
          matZoom *
          matRotation *
          Matrix.CreateTranslation(trCenter);
    }

    private Viewport ConvertViewport
      => UseOwnViewport
        ? new Viewport(0, 0, Width, Height)
        : CoreInfo.Graphics.GraphicsDevice.Viewport;

    public Vector2 ConvertToWorld(Vector2 mCoord)
      => ConvertToWorld(mCoord, ConvertViewport);

    /// <summary>使用指定视口反投影屏幕坐标; Canvas/离屏界面可显式指定自己的窗口视口.</summary>
    public Vector2 ConvertToWorld(Vector2 mCoord, Viewport viewport)
    {
      Vector3 t = new Vector3(mCoord, 0);
      t = viewport.Unproject(t, Projection, View, Matrix.Identity);
      return new Vector2(t.X, t.Y);
    }

    public Vector2 ConvertToScreen(Vector2 wCoord)
      => ConvertToScreen(wCoord, ConvertViewport);

    /// <summary>使用指定视口投影世界坐标.</summary>
    public Vector2 ConvertToScreen(Vector2 wCoord, Viewport viewport)
    {
      Vector3 t = new Vector3(wCoord, 0);
      t = viewport.Project(t, Projection, View, Matrix.Identity);
      return new Vector2(t.X, t.Y);
    }

    public RectangleF ViewBound
      =>
      new RectangleF(
        ConvertToWorld(Vector2.Zero),
        ConvertToWorld(CoreInfo.ViewSizeF)
        );
  }
}