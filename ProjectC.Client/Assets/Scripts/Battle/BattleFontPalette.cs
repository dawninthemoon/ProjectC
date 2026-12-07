using TMPro;
using UnityEngine;

namespace ProjectC.Client
{
    public enum BattleFontRole
    {
        Heading,
        Body,
        Hud,
        Number,
        BodyBold,
    }

    public sealed class BattleFontPalette : ScriptableObject
    {
        [SerializeField] private TMP_FontAsset _koreanHeading;
        [SerializeField] private TMP_FontAsset _japaneseHeading;
        [SerializeField] private TMP_FontAsset _koreanBody;
        [SerializeField] private TMP_FontAsset _japaneseBody;
        [SerializeField] private TMP_FontAsset _koreanHud;
        [SerializeField] private TMP_FontAsset _japaneseHud;
        [SerializeField] private TMP_FontAsset _numbers;
        [SerializeField] private TMP_FontAsset _englishHeading;
        [SerializeField] private TMP_FontAsset _koreanBold;
        [SerializeField] private TMP_FontAsset _japaneseBold;

        public TMP_FontAsset Resolve(BattleFontRole role, string language)
        {
            bool japanese = language == "japanese";
            return role switch
            {
                BattleFontRole.Heading when language == "english" && _englishHeading != null => _englishHeading,
                BattleFontRole.Heading => japanese ? _japaneseHeading : _koreanHeading,
                BattleFontRole.Body => japanese ? _japaneseBody : _koreanBody,
                BattleFontRole.Number => _numbers,
                BattleFontRole.BodyBold => japanese ? _japaneseBold ?? _japaneseBody : _koreanBold ?? _koreanBody,
                _ => japanese ? _japaneseHud : _koreanHud,
            };
        }
    }
}
