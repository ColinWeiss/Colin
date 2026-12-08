namespace Colin.Core.Common
{
  public class SceneManager : ISingleton
  {
    private static Scene _currentScene;
    public static Scene CurrentScene => _currentScene;

    private static Scene _toBeUsedScene;

    private static readonly HashSet<Scene> _preloadedScenes = new HashSet<Scene>();

    private static Dictionary<string, Scene> _permanentScenes = new Dictionary<string, Scene>();

    public SceneManager() { }

    public static DrawableGameComponent Loader;

    /// <summary>最近一次场景激活 (移除旧场景 + 挂载新场景 + OnActivated) 的墙钟耗时.</summary>
    public static double LastActivationMs { get; private set; }

    /// <summary>
    /// 预初始化一个场景但不挂进游戏循环: 创建 RT/模块/UI, 可选执行 Start.
    /// <br>之后用 <see cref="ActivateCached"/> 激活, 避免切换时再做初始化.</br>
    /// <br>调用方需要自己保存/恢复场景初始化期间会改动的全局状态 (例如本地玩家).</br>
    /// </summary>
    public static bool Preload(Scene scene, bool prewarm = true)
    {
      if (scene is null || _preloadedScenes.Contains(scene) || scene == _currentScene)
        return false;
      scene.Initialize();
      scene.InitializeOnSwitch = false;
      if (prewarm && scene.Started is false)
      {
        scene.Start();
        scene.Modules.DoStart();
        scene.Started = true;
      }
      Warm(scene);
      _preloadedScenes.Add(scene);
      return true;
    }

    /// <summary>把一个已经初始化的场景放进缓存, 切换时不再释放.</summary>
    public static void Cache(Scene scene)
    {
      if (scene is not null)
        _preloadedScenes.Add(scene);
    }

    /// <summary>
    /// 预热一次"挂载/卸载": MonoGame 的 DrawableGameComponent 首次加入组件表时会走 LoadContent 等初始化,
    /// 这一步在真正切换场景时会发生几十毫秒尖峰. 预加载阶段先加一次再立刻移除, 把这段成本提前吃掉.
    /// </summary>
    public static void Warm(Scene scene)
    {
      if (scene is null || _currentScene == scene)
        return;
      CoreInfo.Core.Components.Add(scene);
      CoreInfo.Core.Components.Remove(scene);
    }

    /// <summary>把当前场景放进缓存, 便于之后快速切回.</summary>
    public static void CacheCurrent()
    {
      if (_currentScene is not null)
        _preloadedScenes.Add(_currentScene);
    }

    public static bool IsCached(Scene scene) => scene is not null && _preloadedScenes.Contains(scene);

    public static T GetCached<T>() where T : Scene
    {
      foreach (Scene scene in _preloadedScenes)
        if (scene is T typed)
          return typed;
      return null;
    }

    /// <summary>激活缓存里的场景; 未缓存时回退为普通切换.</summary>
    public static void ActivateCached(Scene scene)
    {
      if (scene is not null && _preloadedScenes.Contains(scene))
        _toBeUsedScene = scene;
      else
        SetScene(scene);
    }

    public static T SetScene<T>() where T : Scene, new()
    {
      T scene = new T();
      _toBeUsedScene = scene;
      return scene;
    }
    public static void SetScene(Scene scene)
    {
      _toBeUsedScene = scene;
    }

    /*
    public static void AddPermanentScene(string sceneIdentifier, Scene scene)
    {
      if (_permanentScenes.ContainsKey(sceneIdentifier))
        Console.Log(ConsoleTextType.Error, "Scene", "场景标识符重复.");
      else if (_permanentScenes.ContainsValue(scene))
        Console.Log(ConsoleTextType.Error, "Scene", "场景重复.");
      else
        _permanentScenes.Add(sceneIdentifier, scene);
    }
    public static void SetPermanentScene(string sceneIdentifier)
    {
      if (_permanentScenes.TryGetValue(sceneIdentifier, out Scene scene))
        SetScene(scene);
      else
        Console.Log(ConsoleTextType.Error, "Scene", "场景标识符错误.");
    }
    public static void SetPermanentScene(string sceneIdentifier, Scene scene)
    {
      if (_permanentScenes.ContainsKey(sceneIdentifier))
      {
        SetPermanentScene(sceneIdentifier);
      }
      else
      {
        _permanentScenes.Add(sceneIdentifier, scene);
        SetScene(scene);
      }
    }
    public static T SetPermanentScene<T>(string sceneIdentifier) where T : Scene, new()
    {
      if (_permanentScenes.ContainsKey(sceneIdentifier))
      {
        SetPermanentScene(sceneIdentifier);
      }
      else
      {
        T scene = new T();
        _permanentScenes.Add(sceneIdentifier, scene);
        SetScene(scene);
        return scene;
      }
      return null;
    }
    */

    private static float _disposePromptTimer;
    public static void Update(GameTime gameTime)
    {
      if (_toBeUsedScene is not null)
      {
        bool bench = Environment.GetCommandLineArgs().Contains("--scene-switch-bench");
        System.Diagnostics.Stopwatch watch = System.Diagnostics.Stopwatch.StartNew();
        Scene target = _toBeUsedScene;
        bool targetCached = _preloadedScenes.Contains(target);
        bool currentCached = _currentScene is not null && _preloadedScenes.Contains(_currentScene);
        double removeMs = 0;
        double disposeMs = 0;
        double addMs = 0;
        if (_currentScene is not null)
        {
          _currentScene.OnDeactivated();
          if (_currentScene.InitializeOnSwitch)
          {
            CoreInfo.Core.Window.ClientSizeChanged -= _currentScene.InitRenderTarget;
            CoreInfo.Core.Window.OrientationChanged -= _currentScene.InitRenderTarget;
          }
          CoreInfo.Core.Components.Remove(_currentScene);
          if (Loader is not null)
            CoreInfo.Core.Components.Remove(Loader);
          removeMs = watch.Elapsed.TotalMilliseconds;
          if (targetCached || currentCached)
          {
            // 预加载/缓存场景切换: 旧场景留在内存里, 下次可以直接切回, 不再重新初始化/释放.
            _preloadedScenes.Add(_currentScene);
          }
          else if (_permanentScenes.ContainsValue(_currentScene) is false)
          {
            _currentScene?.Dispose();
          }
          disposeMs = watch.Elapsed.TotalMilliseconds - removeMs;
        }
        CoreInfo.Core.Components.Add(target);
        if (Loader is not null)
          CoreInfo.Core.Components.Add(Loader);
        addMs = watch.Elapsed.TotalMilliseconds - removeMs - disposeMs;
        _currentScene = target;
        _toBeUsedScene = null;
        watch.Stop();
        LastActivationMs = watch.Elapsed.TotalMilliseconds;
        _currentScene.OnActivated();
        if (bench)
        {
          System.Console.WriteLine(string.Concat(
            "[SceneBench] ", target.GetType().Name,
            " total=", LastActivationMs.ToString("0.00"),
            "ms remove=", removeMs.ToString("0.00"),
            " dispose=", disposeMs.ToString("0.00"),
            " add=", addMs.ToString("0.00"),
            " activated=", (LastActivationMs - removeMs - disposeMs - addMs).ToString("0.00")));
        }
      }
    }
  }
}