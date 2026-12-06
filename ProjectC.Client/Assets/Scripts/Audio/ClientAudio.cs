using System;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ProjectC.Client
{
    // One bounded 2D sound service for all scenes. It never reads hidden card data or
    // network commands; callers submit presentation cues after accepted state changes.
    [DefaultExecutionOrder(-300)]
    public sealed class ClientAudio : MonoBehaviour
    {
        private const string LibraryPath = "Audio/ClientSoundLibrary";
        private const string UiVolumeKey = "ProjectC.Audio.UiSfxVolume";
        private const string BattleVolumeKey = "ProjectC.Audio.BattleSfxVolume";
        private const string MusicVolumeKey = "ProjectC.Audio.MusicVolume";
        private const float MusicHeadroom = .44f;
        private const float MusicFadeSeconds = .48f;
        private const float DefaultMusicVolume = .55f;
        private const float DefaultUiVolume = .65f;
        private const float DefaultBattleVolume = .8f;
        private const int UiVoiceCount = 3;
        private const int BattleVoiceCount = 6;
        private const int ResultVoiceCount = 1;
        private const float OutputHeadroom = .7f;
        private const float HitDelay = .065f;
        private const float ResultDelay = .18f;
        private const float MinimumPitch = .5f;
        private const float MaximumPitch = 1.5f;
        private static readonly int CueCount = Enum.GetValues(typeof(SoundCue)).Length;
        private static ClientAudio _instance;
        private readonly SoundDefinition[] _sounds = new SoundDefinition[CueCount];
        private readonly double[] _lastPlayed = new double[CueCount];
        private readonly bool[] _warned = new bool[CueCount];
        private Voice[] _voices;
        private AudioListener _fallbackListener;
        private float _uiVolume;
        private float _battleVolume;
        private float _musicVolume;
        private SoundLibrary _library;
        private AudioSource[] _music;
        private int _musicSlot;
        private float _musicBlend = 1;
        private float _duck = 1;
        private float _duckUntil;
        private MusicCue _musicCue;
        private readonly System.Random _variation = new System.Random();
        private string _turnMatch;
        private int _turnGame, _turnNumber;
        private string _resultMatch;
        private int _resultGame;
        internal event Action<SoundCue> SoundPlayed;
        public static ClientAudio Shared => Ensure();

        private sealed class Voice
        {
            public AudioSource Source;
            public bool Ui;
            public float Gain;
            public double Until;
        }

        public float UiVolume
        {
            get => _uiVolume;
            set => SetVolume(value, true);
        }

        public float BattleVolume
        {
            get => _battleVolume;
            set => SetVolume(value, false);
        }

        public float MusicVolume
        {
            get => _musicVolume;
            set
            {
                if (float.IsNaN(value) || float.IsInfinity(value))
                {
                    throw new ArgumentOutOfRangeException(nameof(value), "Music volume must be finite.");
                }
                _musicVolume = Mathf.Clamp01(value);
                PlayerPrefs.SetFloat(MusicVolumeKey, _musicVolume);
                MixMusic();
            }
        }

        internal MusicCue CurrentMusic => _musicCue;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatic()
        {
            _instance = null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void StartAudio()
        {
            Ensure();
        }

        private static ClientAudio Ensure()
        {
            if (_instance == null)
            {
                _instance = FindFirstObjectByType<ClientAudio>();
                if (_instance == null)
                {
                    _instance = new GameObject("ClientAudio").AddComponent<ClientAudio>();
                }
            }
            return _instance;
        }

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }
            _instance = this;
            DontDestroyOnLoad(gameObject);
            _uiVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(UiVolumeKey, DefaultUiVolume));
            _musicVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(MusicVolumeKey, DefaultMusicVolume));
            _battleVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(BattleVolumeKey, DefaultBattleVolume));
            for (int i = 0; i < CueCount; ++i)
            {
                _lastPlayed[i] = double.NegativeInfinity;
            }
            _library = Resources.Load<SoundLibrary>(LibraryPath);
            if (_library == null)
            {
                Debug.LogWarning("Sound library is missing; sound effects will be skipped.", this);
            }
            else
            {
                foreach (var sound in _library.Sounds ?? Array.Empty<SoundDefinition>())
                {
                    if (sound != null && (uint)sound.Cue < CueCount)
                    {
                        _sounds[(int)sound.Cue] = sound;
                    }
                }
            }
            _voices = new Voice[UiVoiceCount + BattleVoiceCount + ResultVoiceCount];
            for (int i = 0; i < _voices.Length; ++i)
            {
                var source = gameObject.AddComponent<AudioSource>();
                source.playOnAwake = false;
                source.spatialBlend = 0;
                source.loop = false;
                source.dopplerLevel = 0;
                _voices[i] = new Voice { Source = source, Ui = i < UiVoiceCount };
            }
            _music = new[] { gameObject.AddComponent<AudioSource>(), gameObject.AddComponent<AudioSource>() };
            foreach (var channel in _music)
            {
                channel.playOnAwake = false;
                channel.spatialBlend = 0;
                channel.priority = 64;
            }
            // Lobby and deck editor already have listeners. The fallback is enabled only
            // in scenes without one, including standalone BattleScene and prefab previews.
            _fallbackListener = gameObject.AddComponent<AudioListener>();
            RefreshListener();
            SceneManager.sceneLoaded += Loaded;
            SceneManager.sceneUnloaded += Unloaded;
        }

        private void Loaded(Scene scene, LoadSceneMode mode)
        {
            RefreshListener();
            if (mode != LoadSceneMode.Single)
            {
                return;
            }
            SetMusic(scene.name switch
            {
                "LobbyScene" or "ConnectionScene" => MusicCue.Lobby,
                "DeckEditorScene" => MusicCue.Deck,
                "BattleScene" => MusicCue.Battle,
                _ => MusicCue.None,
            });
        }

        internal void SetMusic(MusicCue cue)
        {
            if (_musicCue == cue)
            {
                return;
            }
            _musicCue = cue;
            _musicSlot = 1 - _musicSlot;
            _musicBlend = 0;
            var channel = _music[_musicSlot];
            channel.Stop();
            channel.clip = _library?.Music(cue);
            channel.loop = cue == MusicCue.Lobby || cue == MusicCue.Deck || cue == MusicCue.Battle;
            channel.volume = 0;
            if (channel.clip != null)
            {
                channel.Play();
            }
        }

        private void Update()
        {
            if (_music == null)
            {
                return;
            }
            _musicBlend = Mathf.MoveTowards(_musicBlend, 1, Time.unscaledDeltaTime / MusicFadeSeconds);
            _duck = Mathf.MoveTowards(_duck, Time.unscaledTime < _duckUntil ? .55f : 1,
                Time.unscaledDeltaTime * (Time.unscaledTime < _duckUntil ? 11 : 1.8f));
            MixMusic();
            if (_musicBlend >= 1 && _music[1 - _musicSlot].isPlaying)
            {
                _music[1 - _musicSlot].Stop();
            }
        }

        private void MixMusic()
        {
            if (_music == null)
            {
                return;
            }
            float gain = _musicVolume * _musicVolume * MusicHeadroom * _duck;
            _music[_musicSlot].volume = Mathf.Sin(_musicBlend * Mathf.PI * .5f) * gain;
            _music[1 - _musicSlot].volume = Mathf.Cos(_musicBlend * Mathf.PI * .5f) * gain;
        }

        private void Unloaded(Scene scene)
        {
            RefreshListener();
        }

        private void RefreshListener()
        {
            bool otherListener = false;
            foreach (var listener in FindObjectsByType<AudioListener>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (listener != _fallbackListener && listener.isActiveAndEnabled)
                {
                    otherListener = true;
                    break;
                }
            }
            _fallbackListener.enabled = !otherListener;
        }

        public static bool Play(SoundCue cue)
        {
            return Shared.PlayCue(cue);
        }

        internal static bool PlaySynchronized(SoundCue cue)
        {
            return Shared.PlayCue(cue, synchronized: true);
        }

        private bool PlayCue(SoundCue cue, bool synchronized = false)
        {
            int index = (int)cue;
            if ((uint)index >= CueCount)
            {
                return false;
            }
            var sound = _sounds[index];
            if (sound == null || sound.Clip == null)
            {
                if (!_warned[index])
                {
                    _warned[index] = true;
                    Debug.LogWarning("Missing sound clip for " + cue + "; gameplay continues without it.", this);
                }
                return false;
            }
            bool ui = IsUi(cue);
            if ((ui ? _uiVolume : _battleVolume) <= 0 || AudioListener.volume <= 0 || sound.Gain <= 0)
            {
                return false;
            }
            double now = Time.realtimeSinceStartupAsDouble;
            // A spell can emit SpellActivated and EffectActivated in one event batch.
            // Use one shared gate so its cast is heard once, without delaying state updates.
            int gate = cue == SoundCue.CardUse ? (int)SoundCue.Effect : index;
            if (now - _lastPlayed[gate] < sound.Cooldown)
            {
                return false;
            }
            _lastPlayed[gate] = now;
            bool result = cue == SoundCue.Victory || cue == SoundCue.Defeat;
            int first = ui ? 0 : UiVoiceCount;
            int end = ui ? UiVoiceCount : UiVoiceCount + BattleVoiceCount;
            Voice voice = result ? _voices[_voices.Length - 1] : _voices[first];
            if (!result)
            {
                for (int i = first; i < end; ++i)
                {
                    if (_voices[i].Until <= now)
                    {
                        voice = _voices[i];
                        break;
                    }
                    if (_voices[i].Until < voice.Until)
                    {
                        voice = _voices[i];
                    }
                }
            }
            if (cue == SoundCue.Negate || cue == SoundCue.Hit || cue == SoundCue.Destroy || result)
            {
                _duckUntil = Time.unscaledTime + (result ? .45f : .19f);
            }
            float delay = synchronized ? 0 : cue == SoundCue.Hit ? HitDelay : result ? ResultDelay : 0;
            voice.Source.Stop();
            voice.Source.clip = sound.Clip;
            float variation = result || cue == SoundCue.TurnStart ? 0 : (float)_variation.NextDouble() - .5f;
            voice.Source.pitch = Mathf.Clamp(sound.Pitch * (1 + variation * .08f), MinimumPitch, MaximumPitch);
            voice.Gain = Mathf.Clamp01(sound.Gain * (1 - Mathf.Abs(variation) * .14f));
            voice.Source.volume = voice.Gain * (ui ? _uiVolume : _battleVolume) * OutputHeadroom;
            voice.Until = now + delay + sound.Clip.length / voice.Source.pitch;
            if (delay > 0)
            {
                voice.Source.PlayScheduled(AudioSettings.dspTime + delay);
            }
            else
            {
                voice.Source.Play();
            }
            SoundPlayed?.Invoke(cue);
            return true;
        }

        private static bool IsUi(SoundCue cue)
        {
            return cue == SoundCue.CardSelect || cue == SoundCue.CardDeselect || cue == SoundCue.ButtonClick;
        }

        public void PlayTurn(string match, int game, int turn)
        {
            if (_turnMatch == match && _turnGame == game && _turnNumber == turn)
            {
                return;
            }
            _turnMatch = match;
            _turnGame = game;
            _turnNumber = turn;
            PlayCue(SoundCue.TurnStart);
        }

        public void PlayResult(string match, int game, int winner, int viewer)
        {
            if (_resultMatch == match && _resultGame == game)
            {
                return;
            }
            _resultMatch = match;
            _resultGame = game;
            if (winner > 0 && viewer > 0)
            {
                bool victory = winner == viewer;
                SetMusic(victory ? MusicCue.Victory : MusicCue.Defeat);
                PlayCue(victory ? SoundCue.Victory : SoundCue.Defeat);
            }
        }

        public static void StopBattleIfRunning()
        {
            if (_instance != null)
            {
                _instance.StopBattle();
            }
        }

        public void StopBattle()
        {
            for (int i = UiVoiceCount; i < _voices.Length; ++i)
            {
                _voices[i].Source.Stop();
                _voices[i].Until = 0;
            }
            for (int i = 0; i < CueCount; ++i)
            {
                if (!IsUi((SoundCue)i))
                {
                    _lastPlayed[i] = double.NegativeInfinity;
                }
            }
        }

        private void SetVolume(float value, bool ui)
        {
            if (float.IsNaN(value) || float.IsInfinity(value))
            {
                throw new ArgumentOutOfRangeException(nameof(value), "Sound volume must be finite.");
            }
            value = Mathf.Clamp01(value);
            if (ui)
            {
                _uiVolume = value;
            }
            else
            {
                _battleVolume = value;
            }
            PlayerPrefs.SetFloat(ui ? UiVolumeKey : BattleVolumeKey, value);
            foreach (var voice in _voices)
            {
                if (voice.Ui == ui)
                {
                    voice.Source.volume = value * voice.Gain * OutputHeadroom;
                }
            }
        }

        private void OnApplicationPause(bool paused)
        {
            if (paused)
            {
                PlayerPrefs.Save();
            }
        }

        private void OnApplicationQuit()
        {
            PlayerPrefs.Save();
        }

        private void OnDestroy()
        {
            if (_instance == this)
            {
                SceneManager.sceneLoaded -= Loaded;
                SceneManager.sceneUnloaded -= Unloaded;
                _instance = null;
            }
        }
    }
}
