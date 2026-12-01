#if UNITY_EDITOR
using System;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace ProjectC.Client
{
    public sealed partial class YakouBattlePresenter
    {
        // Synthetic examples use the live prefab anchors and the same renderer.
        // They never submit commands or alter the session snapshot.
        public void PreviewBattleMotion(string cue)
        {
            if (_state == null || !isActiveAndEnabled)
            {
                throw new InvalidOperationException("Open a local Yakou BattleScene before previewing motion.");
            }
            StopBattleMotion();
            int seat = _session.Seat;
            var first = PreviewCard(-1, 2001, 1, 2);
            var second = PreviewCard(-2, 3004, 2, 4);
            var manifested = PreviewCard(-1, 2101, 3, 5);
            var spell = PreviewCard(-3, 2009, 0, 0);
            spell["CardType"] = 1;
            var entry = new JObject { ["Type"] = cue, ["Player"] = seat, ["Slot"] = 2 };
            var events = new JArray(entry);
            switch (cue)
            {
                case "OpponentDraw":
                    entry["Type"] = "Draw";
                    entry["Player"] = 3 - seat;
                    break;
                case "Draw":
                case "Summon":
                case "Discard":
                case "Necromancy":
                case "Destroy":
                    entry["Card"] = first;
                    break;
                case "Devour":
                    entry["Card"] = first;
                    entry["Slot"] = 1;
                    entry["DestinationSlot"] = 2;
                    events.Add(new JObject
                    {
                        ["Type"] = "Summon", ["Player"] = seat, ["Slot"] = 2, ["Card"] = second,
                    });
                    break;
                case "Manifest":
                    entry["PreviousCard"] = first;
                    entry["Card"] = manifested;
                    break;
                case "DirectRaid":
                case "BlockedRaid":
                    entry["Type"] = "Raid";
                    entry["Card"] = first;
                    entry["Direct"] = cue == "DirectRaid";
                    if (cue == "BlockedRaid")
                    {
                        entry["DefenderSlot"] = 2;
                        entry["Defender"] = second;
                    }
                    events.Add(PreviewHealth(3 - seat, cue == "DirectRaid" ? -1 : 2, -1));
                    break;
                case "Spell":
                case "Effect":
                    entry["Card"] = cue == "Spell" ? spell : first;
                    entry["Targets"] = new JArray(new JObject
                    {
                        ["Player"] = 3 - seat, ["Slot"] = 2, ["Card"] = second,
                    });
                    break;
                case "Heal":
                    events = new JArray(PreviewHealth(seat, 2, 2));
                    break;
                case "Resource":
                    var player = _state["Players"].First(item => (int)item["PlayerId"] == seat);
                    string resource = (player["Resources"] as JObject)?.Properties().FirstOrDefault()?.Name ?? "Ki";
                    int current = (int?)player["Resources"]?[resource]?["Current"] ?? (int?)player["Ki"] ?? 0;
                    entry["Resource"] = resource;
                    entry["Previous"] = current;
                    entry["Value"] = current + 1;
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(cue));
            }
            PresentBattleMotion(events, CaptureMotionOrigins());
        }

        private static JObject PreviewCard(int id, int definition, int attack, int hp) => new JObject
        {
            ["Id"] = id, ["DefinitionId"] = definition, ["CardType"] = 0,
            ["Attack"] = attack, ["Hp"] = hp, ["MaxHp"] = hp,
        };

        private static JObject PreviewHealth(int seat, int slot, int delta) => new JObject
        {
            ["Type"] = "Health", ["Player"] = seat, ["Slot"] = slot, ["Delta"] = delta,
        };
    }
}
#endif
