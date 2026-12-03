using System;
using UnityEngine;
using UnityEngine.EventSystems;

namespace ProjectC.Client
{
    public sealed class BattleSlotHover : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        public Action<bool> Changed { private get; set; }

        public void OnPointerEnter(PointerEventData eventData)
        {
            Changed?.Invoke(true);
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            Changed?.Invoke(false);
        }
    }
}
