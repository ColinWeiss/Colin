using Colin.Core.Graphics.Visual.Curve;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Colin.Core.Graphics.Skeleton2D
{
  public enum Skeleton2DInterpolation
  {
    Linear,
    Step,
  }

  public sealed class Skeleton2DKey
  {
    public float Time { get; set; }

    public float Angle { get; set; }

    public Skeleton2DInterpolation Interpolation { get; set; } = Skeleton2DInterpolation.Linear;
  }

  public sealed class Skeleton2DBoneTrack
  {
    public string Bone { get; set; } = string.Empty;

    /// <summary>关键帧之间的曲线插值; 关键帧本身可用 Step 单独打断.</summary>
    public CurveInterpolation Interpolation { get; set; } = CurveInterpolation.Linear;

    public List<Skeleton2DKey> Keys { get; set; } = new();

    public void SortKeys()
      => Keys.Sort((left, right) => left.Time.CompareTo(right.Time));

    public float Sample(float time)
      => Sample(time, 0f, false);

    public float Sample(float time, float duration, bool loop)
    {
      if (Keys.Count == 0)
        return 0f;
      if (loop && duration > 0f && time > duration)
        time %= duration;
      if (Keys.Count == 1 || time <= Keys[0].Time)
        return Keys[0].Angle;
      if (time >= Keys[^1].Time)
        return Keys[^1].Angle;

      int low = 0;
      int high = Keys.Count - 1;
      while (low + 1 < high)
      {
        int middle = (low + high) >> 1;
        if (Keys[middle].Time <= time)
          low = middle;
        else
          high = middle;
      }

      Skeleton2DKey from = Keys[low];
      Skeleton2DKey to = Keys[low + 1];
      if (from.Interpolation == Skeleton2DInterpolation.Step)
        return from.Angle;
      float span = to.Time - from.Time;
      float t = span > 0f ? (time - from.Time) / span : 0f;
      switch (Interpolation)
      {
        case CurveInterpolation.SmoothStep:
          t = t * t * (3f - 2f * t);
          return from.Angle + (to.Angle - from.Angle) * t;
        case CurveInterpolation.CatmullRom:
        case CurveInterpolation.BSpline:
          int unique = Keys.Count;
          if (loop && duration > 0f && Keys.Count >= 3
              && MathF.Abs(Keys[0].Time) <= 1e-3f
              && MathF.Abs(Keys[^1].Time - duration) <= 1e-3f)
            unique = Keys.Count - 1;
          int previous = low > 0 ? low - 1 : loop && unique > 1 ? unique - 1 : 0;
          int next = low + 2 < Keys.Count ? low + 2 : loop && unique > 1 ? (low + 2) % unique : Keys.Count - 1;
          float p0 = Keys[previous].Angle;
          float p3 = Keys[next].Angle;
          return Interpolation == CurveInterpolation.CatmullRom
              ? CurveMath.CatmullRom(p0, from.Angle, to.Angle, p3, t)
              : CurveMath.BSpline(p0, from.Angle, to.Angle, p3, t);
        default:
          return from.Angle + (to.Angle - from.Angle) * t;
      }
    }
  }

  public sealed class Skeleton2DClip
  {
    public string Name { get; set; } = string.Empty;

    public float Duration { get; set; } = 1f;

    public bool Loop { get; set; } = true;

    public List<Skeleton2DBoneTrack> Tracks { get; set; } = new();

    public Skeleton2DBoneTrack FindTrack(string bone)
    {
      for (int i = 0; i < Tracks.Count; i++)
      {
        if (string.Equals(Tracks[i].Bone, bone, StringComparison.Ordinal))
          return Tracks[i];
      }
      return null;
    }

    public float SampleAngle(string bone, float time)
      => FindTrack(bone)?.Sample(time, Duration, Loop) ?? 0f;
  }

  public sealed class Skeleton2DBone
  {
    public string Name { get; set; } = string.Empty;

    public int Parent { get; set; } = -1;

    public float Length { get; set; }

    public float RestAngle { get; set; }
  }

  public sealed class Skeleton2D
  {
    public int Version { get; set; } = 1;

    public List<Skeleton2DBone> Bones { get; set; } = new();

    public List<Skeleton2DClip> Clips { get; set; } = new();

    public Skeleton2DClip FindClip(string name)
    {
      for (int i = 0; i < Clips.Count; i++)
      {
        if (string.Equals(Clips[i].Name, name, StringComparison.Ordinal))
          return Clips[i];
      }
      return null;
    }

    public int IndexOf(string bone)
    {
      for (int i = 0; i < Bones.Count; i++)
      {
        if (string.Equals(Bones[i].Name, bone, StringComparison.Ordinal))
          return i;
      }
      return -1;
    }

    public int[] GetRootIndices()
    {
      List<int> roots = new List<int>();
      for (int i = 0; i < Bones.Count; i++)
      {
        if (Bones[i].Parent < 0)
          roots.Add(i);
      }
      return roots.ToArray();
    }

    public void Validate()
    {
      for (int i = 0; i < Bones.Count; i++)
      {
        Skeleton2DBone bone = Bones[i];
        if (string.IsNullOrWhiteSpace(bone.Name))
          throw new InvalidDataException($"骨骼 {i} 缺少名字.");
        if (bone.Parent >= i || bone.Parent < -1)
          throw new InvalidDataException($"骨骼 {bone.Name} 的父级必须是更早的下标.");
        if (bone.Length < 0f)
          throw new InvalidDataException($"骨骼 {bone.Name} 的长度不能为负.");
      }
      for (int i = 0; i < Clips.Count; i++)
      {
        Skeleton2DClip clip = Clips[i];
        if (string.IsNullOrWhiteSpace(clip.Name))
          throw new InvalidDataException($"动作片段 {i} 缺少名字.");
        if (clip.Duration <= 0f)
          throw new InvalidDataException($"动作片段 {clip.Name} 的时长必须大于 0.");
        for (int t = 0; t < clip.Tracks.Count; t++)
        {
          Skeleton2DBoneTrack track = clip.Tracks[t];
          if (IndexOf(track.Bone) < 0)
            throw new InvalidDataException($"动作片段 {clip.Name} 引用了不存在的骨骼 {track.Bone}.");
          track.SortKeys();
        }
      }
    }

    public static Skeleton2D FromJson(string json)
    {
      Skeleton2D skeleton = JsonSerializer.Deserialize<Skeleton2D>(json, JsonOptions);
      if (skeleton is null)
        throw new InvalidDataException("2D 骨骼文件为空.");
      if (skeleton.Version > 1)
        throw new InvalidDataException($"2D 骨骼文件版本过新: {skeleton.Version}.");
      skeleton.Validate();
      return skeleton;
    }

    public string ToJson()
      => JsonSerializer.Serialize(this, JsonOptions);

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
      WriteIndented = true,
      PropertyNameCaseInsensitive = true,
      Converters = { new JsonStringEnumConverter() },
    };
  }

  public sealed class Skeleton2DPose
  {
    public Vector2[] Heads = Array.Empty<Vector2>();

    public Vector2[] Tails = Array.Empty<Vector2>();

    public float[] WorldAngles = Array.Empty<float>();

    public float[] LocalAngles = Array.Empty<float>();

    public void Evaluate(Skeleton2D skeleton, Skeleton2DClip clip, float time, IReadOnlyList<Vector2> roots, float scale = 1f)
    {
      int count = skeleton.Bones.Count;
      if (Heads.Length != count)
      {
        Heads = new Vector2[count];
        Tails = new Vector2[count];
        WorldAngles = new float[count];
        LocalAngles = new float[count];
      }

      int rootIndex = 0;
      for (int i = 0; i < count; i++)
      {
        Skeleton2DBone bone = skeleton.Bones[i];
        float local = bone.RestAngle + (clip?.SampleAngle(bone.Name, time) ?? 0f);
        LocalAngles[i] = local;

        Vector2 head;
        float world;
        if (bone.Parent < 0)
        {
          head = rootIndex < roots.Count ? roots[rootIndex] : Vector2.Zero;
          rootIndex++;
          world = local;
        }
        else
        {
          head = Tails[bone.Parent];
          world = WorldAngles[bone.Parent] + local;
        }

        Heads[i] = head;
        WorldAngles[i] = world;
        float radians = MathHelper.ToRadians(world);
        Tails[i] = head + new Vector2(-MathF.Sin(radians), MathF.Cos(radians)) * (bone.Length * scale);
      }
    }

    public void BlendFrom(Skeleton2DPose from, float weight)
    {
      if (from.WorldAngles.Length != WorldAngles.Length)
        return;
      for (int i = 0; i < WorldAngles.Length; i++)
        WorldAngles[i] = from.WorldAngles[i] + (WorldAngles[i] - from.WorldAngles[i]) * weight;
    }
  }
}
