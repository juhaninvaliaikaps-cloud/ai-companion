using System;
using UnityEngine;

namespace AICompanion.Avatar
{
    /// <summary>Switches between parts already fitted to this avatar's rig.</summary>
    [DisallowMultipleComponent]
    public sealed class AvatarWardrobe : MonoBehaviour
    {
        [SerializeField] GameObject[] hair = Array.Empty<GameObject>();
        [SerializeField] GameObject[] clothes = Array.Empty<GameObject>();

        public int HairCount => hair.Length;
        public int ClothesCount => clothes.Length;

        public bool SetHair(int index) => SetPart(hair, index);
        public bool SetClothes(int index) => SetPart(clothes, index);

        internal void SetPreviewParts(GameObject[] hairParts, GameObject[] clothesParts)
        {
            hair = hairParts;
            clothes = clothesParts;
        }

        static bool SetPart(GameObject[] parts, int index)
        {
            if (index < 0 || index >= parts.Length || parts[index] == null)
                return false;

            var selected = parts[index];
            for (int i = 0; i < parts.Length; i++)
            {
                if (parts[i] != null)
                    parts[i].SetActive(parts[i] == selected);
            }

            return true;
        }
    }
}
