using System;
using Game.Utils;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectC.Client
{
    public sealed class BattleReferenceHud : MonoBehaviour
    {
        private TMP_Text _actor, _priority, _priorityCaption, _ownHand, _enemyHand, _raidLabel, _manifestLabel;
        private Button _raid, _manifest;
        private string _language;

        private void Awake()
        {
            if (!this.Bind("ReferencePhaseActor", out _actor)
                || !this.Bind("ReferencePriorityOwner", out _priority)
                || !this.Bind("ReferencePriorityCaption", out _priorityCaption)
                || !this.Bind("OwnHandCountText", out _ownHand)
                || !this.Bind("EnemyHandCountText", out _enemyHand)
                || !this.Bind("ReferenceRaidButton", out _raid)
                || !this.Bind("ReferenceManifestButton", out _manifest)
                || !_raid.Bind("ReferenceActionLabel", out _raidLabel)
                || !_manifest.Bind("ReferenceActionLabel", out _manifestLabel))
            {
                throw new InvalidOperationException("BattleScreen requires the authored reference HUD controls.");
            }

            SetActionAvailability(false, false);
            RefreshLabels();
        }

        public void BindActions(Action raid, Action manifest)
        {
            _raid.onClick.AddListener(() => raid());
            _manifest.onClick.AddListener(() => manifest());
        }

        public void SetActionAvailability(bool raid, bool manifest)
        {
            _raid.interactable = raid;
            _manifest.interactable = manifest;
        }

        public void Render(int ownSeat, int activeSeat, int prioritySeat, int ownHand, int enemyHand)
        {
            RefreshLabels();
            _actor.text = BattleText.Get(activeSeat == 0 ? "ui.turn.waiting"
                : activeSeat == ownSeat ? "ui.turn.yours" : "ui.turn.theirs");
            _priority.text = prioritySeat == 0 ? "—"
                : BattleText.Get(prioritySeat == ownSeat ? "ui.battle.reference.player" : "ui.battle.reference.enemy");
            _ownHand.text = ownHand.ToString();
            _enemyHand.text = enemyHand.ToString();
        }

        private void RefreshLabels()
        {
            var language = CardPresentation.Library.Localization.Language;
            if (_language == language)
            {
                return;
            }

            _language = language;
            foreach (var label in new[] { _priorityCaption, _raidLabel, _manifestLabel })
            {
                label.GetComponent<LocalizedBattleFont>().Apply(language);
            }
            _priorityCaption.text = BattleText.Get("ui.battle.reference.priority");
            _raidLabel.text = BattleText.Get("ui.battle.reference.raid");
            _manifestLabel.text = BattleText.Get("ui.battle.reference.manifest");
        }
    }
}
