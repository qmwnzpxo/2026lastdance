using UnityEngine;

namespace UnMachine.Boss
{
    /// <summary>
    /// 보스 연출 공용 도구 (2026-11-30): 코드로 만드는 임시 파티클(터지는 먼지 / 따라다니는 꼬리), 흰 사각 스프라이트, 화면 흔들림.
    /// 프로젝트에 맞는 이펙트 에셋이 없어서 쓰는 임시 연출 — 에셋이 생기면 각 사용처의 프리팹 칸으로 교체.
    /// </summary>
    /// <remarks>재질·스프라이트는 1개씩 만들어 공유한다 (DontSave). 파티클 오브젝트는 사용처가 1개 만들어 재사용·파괴한다.</remarks>
    public static class BossFx
    {
        private const string ParticleShader = "Sprites/Default"; // 기본 내장 셰이더 (빌드에 항상 포함)
        private const float WhitePixelsPerUnit = 4f;             // Texture2D.whiteTexture 4×4 → 1 Unit

        private static Material s_particleMaterial;
        private static Sprite s_whiteCenter;
        private static Sprite s_whiteLeft;
        private static CameraFollow s_cameraFollow;

        /// <summary>임시 파티클용 공유 재질. 셰이더가 없으면 null.</summary>
        public static Material ParticleMaterial
        {
            get
            {
                if (s_particleMaterial == null)
                {
                    Shader shader = Shader.Find(ParticleShader);
                    if (shader != null)
                    {
                        s_particleMaterial = new Material(shader) { name = "BossFx Particle (임시)", hideFlags = HideFlags.DontSave };
                    }
                }

                return s_particleMaterial;
            }
        }

        private const string SilhouetteShader = "GUI/Text Shader"; // 스프라이트 알파만 쓰는 단색 (피격 흰색과 같은 방식)
        private static Material s_silhouetteMaterial;

        /// <summary>스프라이트 모양 그대로 단색으로 그리는 공유 재질 (잔상용, 색은 SpriteRenderer.color). 셰이더가 없으면 null.</summary>
        public static Material SilhouetteMaterial
        {
            get
            {
                if (s_silhouetteMaterial == null)
                {
                    Shader shader = Shader.Find(SilhouetteShader);
                    if (shader != null)
                    {
                        s_silhouetteMaterial = new Material(shader) { name = "BossFx Silhouette (임시)", hideFlags = HideFlags.DontSave };
                    }
                }

                return s_silhouetteMaterial;
            }
        }

        /// <summary>가운데 기준 1×1 Unit 흰 사각형.</summary>
        public static Sprite WhiteSpriteCenter => GetWhite(ref s_whiteCenter, new Vector2(0.5f, 0.5f));

        /// <summary>왼쪽 가운데 기준 1×1 Unit 흰 사각형 (한쪽으로 늘어나는 띠용).</summary>
        public static Sprite WhiteSpriteLeft => GetWhite(ref s_whiteLeft, new Vector2(0f, 0.5f));

        private const int RingTextureSize = 64;
        private static Sprite s_ring;
        private static Sprite s_softCircle;

        /// <summary>가운데가 진하고 가장자리로 갈수록 투명해지는 원 (그림자·빛 번짐용). 1×1 Unit, 피벗 가운데.</summary>
        public static Sprite SoftCircleSprite
        {
            get
            {
                if (s_softCircle == null)
                {
                    var texture = new Texture2D(RingTextureSize, RingTextureSize, TextureFormat.RGBA32, false)
                    {
                        filterMode = FilterMode.Bilinear,
                        wrapMode = TextureWrapMode.Clamp,
                        hideFlags = HideFlags.DontSave,
                        name = "SoftCircle (임시)",
                    };

                    var pixels = new Color[RingTextureSize * RingTextureSize];
                    float half = RingTextureSize * 0.5f;
                    for (int y = 0; y < RingTextureSize; y++)
                    {
                        for (int x = 0; x < RingTextureSize; x++)
                        {
                            float dx = (x + 0.5f - half) / half;
                            float dy = (y + 0.5f - half) / half;
                            float r = Mathf.Sqrt(dx * dx + dy * dy);
                            float alpha = Mathf.Clamp01(1f - r);
                            pixels[y * RingTextureSize + x] = new Color(1f, 1f, 1f, alpha * alpha * (3f - 2f * alpha));
                        }
                    }

                    texture.SetPixels(pixels);
                    texture.Apply(false, true);
                    s_softCircle = Sprite.Create(
                        texture, new Rect(0f, 0f, RingTextureSize, RingTextureSize), new Vector2(0.5f, 0.5f), RingTextureSize);
                    s_softCircle.hideFlags = HideFlags.DontSave;
                }

                return s_softCircle;
            }
        }

        /// <summary>
        /// 고리 모양 (2026-11-30, 경고 마커 링·충격 고리용): 가운데 비고 테두리만 흰색, 가장자리는 부드럽게. 1×1 Unit, 피벗 가운데.
        /// </summary>
        public static Sprite RingSprite
        {
            get
            {
                if (s_ring == null)
                {
                    var texture = new Texture2D(RingTextureSize, RingTextureSize, TextureFormat.RGBA32, false)
                    {
                        filterMode = FilterMode.Bilinear,
                        wrapMode = TextureWrapMode.Clamp,
                        hideFlags = HideFlags.DontSave,
                        name = "Ring (임시)",
                    };

                    var pixels = new Color[RingTextureSize * RingTextureSize];
                    float half = RingTextureSize * 0.5f;
                    for (int y = 0; y < RingTextureSize; y++)
                    {
                        for (int x = 0; x < RingTextureSize; x++)
                        {
                            float dx = (x + 0.5f - half) / half;
                            float dy = (y + 0.5f - half) / half;
                            float r = Mathf.Sqrt(dx * dx + dy * dy); // 0 = 가운데, 1 = 가장자리
                            // 반지름 0.82 근처 두께 0.14 의 고리, 양쪽 부드럽게
                            float alpha = Mathf.Clamp01(1f - Mathf.Abs(r - 0.82f) / 0.09f);
                            pixels[y * RingTextureSize + x] = new Color(1f, 1f, 1f, alpha);
                        }
                    }

                    texture.SetPixels(pixels);
                    texture.Apply(false, true);
                    s_ring = Sprite.Create(
                        texture, new Rect(0f, 0f, RingTextureSize, RingTextureSize), new Vector2(0.5f, 0.5f), RingTextureSize);
                    s_ring.hideFlags = HideFlags.DontSave;
                }

                return s_ring;
            }
        }

        private const int ArcTextureWidth = 64;
        private const int ArcTextureHeight = 32;
        private static Sprite s_shockwaveArc;

        /// <summary>
        /// 충격파 파동 모양 (2026-11-30): 오른쪽이 앞. 앞 가장자리는 위로 갈수록 뒤로 휘고(밀려오는 벽),
        /// 앞쪽은 흰-노랑으로 밝고 뒤로 갈수록 주황 → 붉은 갈색으로 흐려진다. 피벗 = 앞-아래 (1, 0), 크기 1×1 Unit.
        /// 픽셀 아트에 맞게 Point 필터.
        /// </summary>
        public static Sprite ShockwaveArcSprite
        {
            get
            {
                if (s_shockwaveArc == null)
                {
                    s_shockwaveArc = CreateShockwaveArc();
                }

                return s_shockwaveArc;
            }
        }

        private static Sprite CreateShockwaveArc()
        {
            var texture = new Texture2D(ArcTextureWidth, ArcTextureHeight, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.DontSave,
                name = "ShockwaveArc (임시)",
            };

            var core = new Color(1f, 0.97f, 0.75f);   // 앞 가장자리: 흰-노랑
            var mid = new Color(1f, 0.55f, 0.15f);    // 중간: 주황
            var tail = new Color(0.75f, 0.22f, 0.08f); // 꼬리: 붉은 갈색
            var pixels = new Color[ArcTextureWidth * ArcTextureHeight];
            for (int y = 0; y < ArcTextureHeight; y++)
            {
                float v = (y + 0.5f) / ArcTextureHeight;            // 0 = 바닥, 1 = 꼭대기
                float front = 1f - 0.35f * v * v;                    // 위로 갈수록 뒤로 휨
                float topFade = v > 0.8f ? (1f - v) / 0.2f : 1f;    // 꼭대기 부드럽게
                for (int x = 0; x < ArcTextureWidth; x++)
                {
                    float u = (x + 0.5f) / ArcTextureWidth;          // 0 = 꼬리, 1 = 앞
                    float behind = front - u;                         // 앞 가장자리에서 뒤로 얼마나
                    Color color = Color.clear;
                    if (behind >= 0f)
                    {
                        float alpha;
                        if (behind < 0.06f)
                        {
                            color = core;
                            alpha = 1f;
                        }
                        else
                        {
                            float t = Mathf.Clamp01((behind - 0.06f) / 0.6f);
                            color = t < 0.4f ? Color.Lerp(core, mid, t / 0.4f) : Color.Lerp(mid, tail, (t - 0.4f) / 0.6f);
                            alpha = Mathf.Exp(-(behind - 0.06f) * 4f) * 0.85f;
                        }

                        color.a = Mathf.Clamp01(alpha * topFade);
                    }

                    pixels[y * ArcTextureWidth + x] = color;
                }
            }

            texture.SetPixels(pixels);
            texture.Apply(false, true);
            Sprite sprite = Sprite.Create(
                texture, new Rect(0f, 0f, ArcTextureWidth, ArcTextureHeight), new Vector2(1f, 0f), ArcTextureWidth);
            sprite.hideFlags = HideFlags.DontSave;
            return sprite;
        }

        /// <summary>
        /// 한 번 터지는 파티클 (먼지·파편). 재생은 <see cref="PlayAt"/>.
        /// </summary>
        /// <param name="direction">퍼지는 방향 (월드 XY). 위로 = Vector2.up.</param>
        /// <param name="coneAngle">퍼지는 각도 (도).</param>
        /// <param name="radius">발생 반지름.</param>
        public static ParticleSystem CreateBurst(
            string name, Color color, int count, Vector2 speed, Vector2 size, Vector2 lifetime,
            float gravity, Vector2 direction, float coneAngle, float radius, int sortingOrder)
        {
            ParticleSystem ps = CreateBase(name, color, speed, size, lifetime, gravity, sortingOrder, out GameObject _);
            if (ps == null)
            {
                return null;
            }

            ParticleSystem.MainModule main = ps.main;
            main.loop = false;
            main.duration = 0.3f;

            ParticleSystem.EmissionModule emission = ps.emission;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)Mathf.Clamp(count, 1, 200)) });

            SetCone(ps, direction, coneAngle, radius);
            return ps;
        }

        /// <summary>계속 뿜는 꼬리 (연기·먼지). Play/Stop 과 위치 갱신은 사용처가 한다.</summary>
        public static ParticleSystem CreateTrail(
            string name, Color color, float ratePerSecond, Vector2 speed, Vector2 size, Vector2 lifetime,
            float gravity, Vector2 direction, float coneAngle, int sortingOrder)
        {
            ParticleSystem ps = CreateBase(name, color, speed, size, lifetime, gravity, sortingOrder, out GameObject _);
            if (ps == null)
            {
                return null;
            }

            ParticleSystem.MainModule main = ps.main;
            main.loop = true;
            main.duration = 1f;

            ParticleSystem.EmissionModule emission = ps.emission;
            emission.rateOverTime = ratePerSecond;

            SetCone(ps, direction, coneAngle, 0.2f);

            ParticleSystem.SizeOverLifetimeModule grow = ps.sizeOverLifetime;
            grow.enabled = true;
            grow.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.7f, 1f, 1.6f));
            return ps;
        }

        /// <summary>그 위치에서 처음부터 다시 터뜨린다. null 이면 무시.</summary>
        public static void PlayAt(ParticleSystem ps, Vector3 position)
        {
            if (ps == null)
            {
                return;
            }

            ps.transform.position = position;
            ps.Clear(true);
            ps.Play(true);
        }

        /// <summary>퍼지는 방향을 바꾼다 (좌우 반전 등).</summary>
        public static void SetDirection(ParticleSystem ps, Vector2 direction)
        {
            if (ps == null || direction == Vector2.zero)
            {
                return;
            }

            ParticleSystem.ShapeModule shape = ps.shape;
            shape.rotation = DirectionToEuler(direction);
        }

        /// <summary>
        /// 화면 흔들림 (CSH CameraFollow.ShakeCamera). 카메라가 없으면 무시. 진행 중 흔들림은 새 요청으로 교체된다.
        /// </summary>
        public static void Shake(float duration, float magnitude)
        {
            if (duration <= 0f || magnitude <= 0f)
            {
                return;
            }

            if (s_cameraFollow == null)
            {
                // ★ [현민(LHM) 작업 · 외부 스크립트] CSH/CameraFollow.ShakeCamera 호출 — CSH 파일은 수정하지 않음
                s_cameraFollow = Object.FindAnyObjectByType<CameraFollow>(); // guard-allow: 없을 때만 1회 검색 후 캐시
            }

            if (s_cameraFollow != null)
            {
                s_cameraFollow.ShakeCamera(duration, magnitude);
            }
        }

        private static ParticleSystem CreateBase(
            string name, Color color, Vector2 speed, Vector2 size, Vector2 lifetime, float gravity, int sortingOrder,
            out GameObject go)
        {
            go = null;
            Material material = ParticleMaterial;
            if (material == null)
            {
                return null;
            }

            go = new GameObject(name);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            ParticleSystem.MainModule main = ps.main;
            main.playOnAwake = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(lifetime.x, lifetime.y);
            main.startSpeed = new ParticleSystem.MinMaxCurve(speed.x, speed.y);
            main.startSize = new ParticleSystem.MinMaxCurve(size.x, size.y);
            main.startColor = color;
            main.gravityModifier = gravity;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 200;

            ParticleSystem.ColorOverLifetimeModule fade = ps.colorOverLifetime;
            fade.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
            fade.color = gradient;

            var particleRenderer = go.GetComponent<ParticleSystemRenderer>();
            particleRenderer.sharedMaterial = material;
            particleRenderer.sortingOrder = sortingOrder;
            return ps;
        }

        private static void SetCone(ParticleSystem ps, Vector2 direction, float coneAngle, float radius)
        {
            ParticleSystem.ShapeModule shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = Mathf.Clamp(coneAngle, 0f, 89f);
            shape.radius = Mathf.Max(0.01f, radius);
            shape.rotation = DirectionToEuler(direction == Vector2.zero ? Vector2.up : direction);
        }

        /// <summary>원뿔 축(로컬 +Z)이 월드 XY 방향을 보게 하는 회전.</summary>
        private static Vector3 DirectionToEuler(Vector2 direction)
        {
            return Quaternion.LookRotation(new Vector3(direction.x, direction.y, 0f), Vector3.forward).eulerAngles;
        }

        private static Sprite GetWhite(ref Sprite cache, Vector2 pivot)
        {
            if (cache == null)
            {
                Texture2D texture = Texture2D.whiteTexture;
                cache = Sprite.Create(texture, new Rect(0f, 0f, texture.width, texture.height), pivot, WhitePixelsPerUnit);
                cache.hideFlags = HideFlags.DontSave;
            }

            return cache;
        }
    }
}
