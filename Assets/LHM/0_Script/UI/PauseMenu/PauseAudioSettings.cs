using UnityEngine;
using UnityEngine.Audio;

namespace UnMachine.UI
{
    /// <summary>
    /// 일시정지 메뉴의 볼륨 설정. 메인 메뉴 설정(Heat UI SliderManager + UIManagerAudio)과
    /// 같은 저장 키·같은 믹서 파라미터·같은 dB 변환을 써서, 어느 쪽에서 바꿔도 값이 서로 맞는다.
    /// </summary>
    public static class PauseAudioSettings
    {
        /// <summary>볼륨 채널 (메인 설정 슬라이더 4개와 같은 순서).</summary>
        public enum Channel
        {
            Master,
            Music,
            Sfx,
            Ui,
        }

        public const int ChannelCount = 4;

        // Heat SliderManager 는 "Slider_" + saveKey 로 저장한다. Main 씬 saveKey: MasterVolume / MusicVolume / SFXVolume / UIVolume
        private static readonly string[] SaveKeys =
        {
            "Slider_MasterVolume", "Slider_MusicVolume", "Slider_SFXVolume", "Slider_UIVolume",
        };

        // Heat _Mixer.mixer 의 노출 파라미터 (UIManagerAudio 와 같음)
        private static readonly string[] MixerParams = { "Master", "Music", "SFX", "UI" };

        private const float MinVolume = 0.0001f; // Log10(0) 방지 = -80dB (사실상 무음)
        private const float DefaultVolume = 1f;  // 저장값이 없을 때 (메인 설정을 한 번도 안 연 경우)
        private const float DecibelPerLog = 20f;

        /// <summary>저장된 볼륨 (0.0001~1).</summary>
        public static float Get(Channel channel)
        {
            return Mathf.Clamp(PlayerPrefs.GetFloat(SaveKeys[(int)channel], DefaultVolume), MinVolume, 1f);
        }

        /// <summary>볼륨을 저장하고 믹서에 바로 적용한다. mixer 가 없으면 저장만 한다.</summary>
        public static void Set(AudioMixer mixer, Channel channel, float volume)
        {
            float clamped = Mathf.Clamp(volume, MinVolume, 1f);
            PlayerPrefs.SetFloat(SaveKeys[(int)channel], clamped);
            Apply(mixer, channel, clamped);
        }

        private static void Apply(AudioMixer mixer, Channel channel, float volume)
        {
            if (mixer == null)
            {
                return;
            }

            mixer.SetFloat(MixerParams[(int)channel], Mathf.Log10(volume) * DecibelPerLog);
        }

        /// <summary>
        /// 씬의 AudioSource 출력 그룹에서 믹서를 찾는다 (게임 소리는 Heat _Mixer 의 그룹으로 나감).
        /// 직렬화 참조를 줄 수 없는 자동 생성 오브젝트라 초기화 때 1회만 찾는다.
        /// </summary>
        public static AudioMixer FindMixer()
        {
            AudioSource[] sources = Object.FindObjectsByType<AudioSource>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < sources.Length; i++)
            {
                AudioMixerGroup group = sources[i].outputAudioMixerGroup;
                if (group != null && group.audioMixer != null)
                {
                    return group.audioMixer;
                }
            }

            return null;
        }
    }
}
