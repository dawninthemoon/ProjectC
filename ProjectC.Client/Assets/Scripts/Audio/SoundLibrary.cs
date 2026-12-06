using System;
using UnityEngine;

namespace ProjectC.Client
{
    public enum SoundCue
    {
        CardSelect,
        CardDeselect,
        Draw,
        CardUse,
        Summon,
        Attack,
        Hit,
        Destroy,
        Transform,
        Effect,
        TurnStart,
        ButtonClick,
        Victory,
        Defeat,
        Move,
        SpecialSummon,
        Response,
        ChainStart,
        Negate,
        Damage,
        Heal,
        Resource,
        StatUp,
        StatDown,
        Ward,
        MillTick,
    }

    public enum MusicCue
    {
        None,
        Lobby,
        Deck,
        Battle,
        Victory,
        Defeat,
    }

    [Serializable]
    public sealed class SoundDefinition
    {
        public SoundCue Cue;
        public AudioClip Clip;
        [Range(0, 1)] public float Gain = .6f;
        [Range(.5f, 1.5f)] public float Pitch = 1;
        [Min(0)] public float Cooldown = .1f;
    }

    [CreateAssetMenu(menuName = "Project C/Sound library")]
    public sealed class SoundLibrary : ScriptableObject
    {
        public AudioClip LobbyTheme, DeckTheme, BattleTheme, VictoryTheme, DefeatTheme;

        public AudioClip Music(MusicCue cue)
        {
            return cue switch
            {
                MusicCue.Lobby => LobbyTheme,
                MusicCue.Deck => DeckTheme,
                MusicCue.Battle => BattleTheme,
                MusicCue.Victory => VictoryTheme,
                MusicCue.Defeat => DefeatTheme,
                _ => null,
            };
        }

        public SoundDefinition[] Sounds = Array.Empty<SoundDefinition>();
    }
}
