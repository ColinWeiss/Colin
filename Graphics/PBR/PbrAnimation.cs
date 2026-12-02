namespace Colin.Core.Graphics.PBR
{
  /// <summary>
  /// 一段动画求值后的整副节点 TRS 快照; 混合时先分别采样前后两段, 再逐节点插值.
  /// </summary>
  internal sealed class PbrPoseBuffer
  {
    public Vector3[] Translations = Array.Empty<Vector3>();
    public Quaternion[] Rotations = Array.Empty<Quaternion>();
    public Vector3[] Scales = Array.Empty<Vector3>();

    public void Reset(PbrModel model)
    {
      int count = model.Nodes.Count;
      if (Translations.Length != count)
      {
        Translations = new Vector3[count];
        Rotations = new Quaternion[count];
        Scales = new Vector3[count];
      }

      for (int i = 0; i < count; i++)
      {
        PbrNode node = model.Nodes[i];
        Translations[i] = node.BindTranslation;
        Rotations[i] = node.BindRotation;
        Scales[i] = node.BindScale;
      }
    }

    public void BlendTo(PbrModel model, PbrPoseBuffer target, float weight)
    {
      for (int i = 0; i < model.Nodes.Count; i++)
      {
        PbrNode node = model.Nodes[i];
        node.Translation = Vector3.Lerp(Translations[i], target.Translations[i], weight);
        node.Rotation = Quaternion.Slerp(Rotations[i], target.Rotations[i], weight);
        node.Scale = Vector3.Lerp(Scales[i], target.Scales[i], weight);
        node.RebuildLocal();
      }
    }
  }

  /// <summary>
  /// 一条节点动画通道. glTF 的平移/旋转/缩放是三条独立时间线, 这里分开存并各自插值.
  /// </summary>
  internal sealed class PbrAnimationChannel
  {
    public int NodeIndex;

    public float[] PositionTimes = Array.Empty<float>();
    public Vector3[] Positions = Array.Empty<Vector3>();

    public float[] RotationTimes = Array.Empty<float>();
    public Quaternion[] Rotations = Array.Empty<Quaternion>();

    public float[] ScaleTimes = Array.Empty<float>();
    public Vector3[] Scales = Array.Empty<Vector3>();

    public void Apply(PbrNode node, float time)
    {
      if (Positions.Length > 0)
        node.Translation = SampleVector3(PositionTimes, Positions, time);
      if (Rotations.Length > 0)
        node.Rotation = SampleQuaternion(RotationTimes, Rotations, time);
      if (Scales.Length > 0)
        node.Scale = SampleVector3(ScaleTimes, Scales, time);
      node.RebuildLocal();
    }

    public void ApplyTo(PbrPoseBuffer buffer, float time)
    {
      if (NodeIndex < 0 || NodeIndex >= buffer.Translations.Length)
        return;
      if (Positions.Length > 0)
        buffer.Translations[NodeIndex] = SampleVector3(PositionTimes, Positions, time);
      if (Rotations.Length > 0)
        buffer.Rotations[NodeIndex] = SampleQuaternion(RotationTimes, Rotations, time);
      if (Scales.Length > 0)
        buffer.Scales[NodeIndex] = SampleVector3(ScaleTimes, Scales, time);
    }

    private static int FindKey(float[] times, float time)
    {
      if (times.Length <= 1 || time <= times[0])
        return 0;
      if (time >= times[^1])
        return times.Length - 1;

      int low = 0;
      int high = times.Length - 1;
      while (low + 1 < high)
      {
        int middle = (low + high) >> 1;
        if (times[middle] <= time)
          low = middle;
        else
          high = middle;
      }
      return low;
    }

    private static Vector3 SampleVector3(float[] times, Vector3[] values, float time)
    {
      int index = FindKey(times, time);
      if (index >= times.Length - 1)
        return values[^1];
      float span = times[index + 1] - times[index];
      float t = span > 0f ? (time - times[index]) / span : 0f;
      return Vector3.Lerp(values[index], values[index + 1], t);
    }

    private static Quaternion SampleQuaternion(float[] times, Quaternion[] values, float time)
    {
      int index = FindKey(times, time);
      if (index >= times.Length - 1)
        return values[^1];
      float span = times[index + 1] - times[index];
      float t = span > 0f ? (time - times[index]) / span : 0f;
      return Quaternion.Slerp(values[index], values[index + 1], t);
    }
  }

  public sealed class PbrAnimationClip
  {
    public string Name = string.Empty;

    public float Duration;

    public int ChannelCount => _channels.Length;

    internal PbrAnimationChannel[] _channels = Array.Empty<PbrAnimationChannel>();

    public void Apply(PbrModel model, float time)
    {
      PbrNode[] nodes = model.NodeArray;
      if (nodes is null)
        return;
      for (int i = 0; i < _channels.Length; i++)
      {
        PbrAnimationChannel channel = _channels[i];
        if (channel.NodeIndex >= 0 && channel.NodeIndex < nodes.Length)
          channel.Apply(nodes[channel.NodeIndex], time);
      }
    }

    internal void Sample(PbrModel model, float time, PbrPoseBuffer buffer)
    {
      buffer.Reset(model);
      for (int i = 0; i < _channels.Length; i++)
        _channels[i].ApplyTo(buffer, time);
    }
  }

  public sealed class PbrAnimationPlayer
  {
    public PbrAnimationClip Clip { get; private set; }

    public float Time { get; private set; }

    public float Speed = 1f;

    public bool Loop = true;

    public bool IsPlaying = true;

    public int LoopCount { get; private set; }

    public PbrAnimationPlayer(PbrAnimationClip clip)
    {
      Clip = clip;
    }

    public void Reset()
    {
      Time = 0f;
      LoopCount = 0;
    }

    /// <summary>把播放头定位到指定时间 (走跑切换时对齐相位用).</summary>
    public void Seek(float time)
    {
      float duration = Clip?.Duration ?? 0f;
      if (duration <= 0f)
      {
        Time = 0f;
        return;
      }

      Time = time % duration;
      if (Time < 0f)
        Time += duration;
      IsPlaying = true;
    }

    /// <summary>推进时间并返回是否有变化. 循环播放时按 Duration 取模.</summary>
    public bool Advance(float deltaSeconds)
    {
      if (IsPlaying is false || Clip is null || deltaSeconds <= 0f)
        return false;

      Time += deltaSeconds * Speed;
      float duration = Clip.Duration;
      if (duration <= 0f)
        return true;

      if (Time >= duration)
      {
        if (Loop)
        {
          int loops = (int)(Time / duration);
          Time -= duration * loops;
          LoopCount += loops;
        }
        else
        {
          Time = duration;
          IsPlaying = false;
        }
      }
      else if (Time < 0f)
      {
        Time = Loop ? Time % duration + duration : 0f;
      }
      return true;
    }

    public void Apply(PbrModel model)
    {
      Clip?.Apply(model, Time);
    }
  }

  /// <summary>
  /// 通用动作混合器: 当前段与上一段各自推进, 按权重逐节点插值, 支持走跑相位对齐.
  /// </summary>
  public sealed class PbrAnimationMixer
  {
    private readonly PbrModel _model;
    private readonly PbrPoseBuffer _previousPose = new PbrPoseBuffer();
    private readonly PbrPoseBuffer _currentPose = new PbrPoseBuffer();

    public PbrAnimationPlayer Current { get; private set; }

    public PbrAnimationPlayer Previous { get; private set; }

    public float FadeDuration { get; private set; }

    public float FadeElapsed { get; private set; }

    public bool IsBlending => Previous is not null && FadeDuration > 0f;

    public float Weight
    {
      get
      {
        if (IsBlending is false)
          return 1f;
        float t = Math.Clamp(FadeElapsed / FadeDuration, 0f, 1f);
        return t * t * (3f - 2f * t);
      }
    }

    public PbrAnimationMixer(PbrModel model)
    {
      _model = model;
    }

    public bool Play(string animationName, bool loop, float fadeSeconds = 0f, bool syncPhase = false)
    {
      if (_model.Animations.TryGetValue(animationName, out PbrAnimationClip clip) is false)
      {
        Console.Log(ConsoleTextType.Warning, "PBR", $"模型 '{_model.Name}' 没有动画 '{animationName}'");
        return false;
      }

      PbrAnimationPlayer next = new PbrAnimationPlayer(clip) { Loop = loop };
      if (syncPhase && Current?.Clip is not null && clip.Duration > 0f)
      {
        float duration = Current.Clip.Duration;
        float phase = duration > 0f ? Current.Time / duration : 0f;
        next.Seek(clip.Duration * phase);
      }

      if (Current is null || fadeSeconds <= 0f)
      {
        Current = next;
        Previous = null;
        FadeDuration = 0f;
        FadeElapsed = 0f;
      }
      else
      {
        Previous = Current;
        Current = next;
        FadeDuration = fadeSeconds;
        FadeElapsed = 0f;
      }
      return true;
    }

    public bool Update(float deltaSeconds)
    {
      bool changed = false;
      if (Current is not null && Current.Advance(deltaSeconds))
        changed = true;
      if (Previous is not null)
      {
        Previous.Advance(deltaSeconds);
        FadeElapsed += deltaSeconds;
        changed = true;
        if (FadeElapsed >= FadeDuration)
        {
          Previous = null;
          FadeDuration = 0f;
          FadeElapsed = 0f;
        }
      }
      return changed;
    }

    public void Apply(PbrModel model)
    {
      if (Current?.Clip is null)
        return;

      if (IsBlending is false || Previous?.Clip is null)
      {
        Current.Clip.Apply(model, Current.Time);
        return;
      }

      Previous.Clip.Sample(model, Previous.Time, _previousPose);
      Current.Clip.Sample(model, Current.Time, _currentPose);
      _previousPose.BlendTo(model, _currentPose, Weight);
    }

    public void Stop()
    {
      Current = null;
      Previous = null;
      FadeDuration = 0f;
      FadeElapsed = 0f;
    }
  }
}
