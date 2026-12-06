using AICompanion.Avatar;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace AICompanion.Tests.EditMode
{
    public sealed class AvatarWardrobeTests
    {
        GameObject _avatar;
        GameObject _shortHair;
        GameObject _longHair;
        GameObject _goldTop;
        GameObject _mintTop;
        AvatarWardrobe _wardrobe;

        [SetUp]
        public void SetUp()
        {
            _avatar = new GameObject("Avatar");
            _shortHair = AddPart("Short");
            _longHair = AddPart("Long");
            _goldTop = AddPart("Gold");
            _mintTop = AddPart("Mint");
            _wardrobe = _avatar.AddComponent<AvatarWardrobe>();

            var properties = new SerializedObject(_wardrobe);
            SetOptions(properties.FindProperty("hair"), _shortHair, _longHair);
            SetOptions(properties.FindProperty("clothes"), _goldTop, _mintTop);
            properties.ApplyModifiedPropertiesWithoutUndo();
            _wardrobe.SetHair(0);
            _wardrobe.SetClothes(0);
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_avatar);
        }

        [Test]
        public void HairAndClothesChangeIndependently()
        {
            Assert.That(_wardrobe.SetHair(1), Is.True);
            Assert.That(_shortHair.activeSelf, Is.False);
            Assert.That(_longHair.activeSelf, Is.True);
            Assert.That(_goldTop.activeSelf, Is.True);
            Assert.That(_mintTop.activeSelf, Is.False);

            Assert.That(_wardrobe.SetClothes(1), Is.True);
            Assert.That(_goldTop.activeSelf, Is.False);
            Assert.That(_mintTop.activeSelf, Is.True);
            Assert.That(_longHair.activeSelf, Is.True);
        }

        [TestCase(-1)]
        [TestCase(2)]
        public void InvalidOptionKeepsTheCurrentPart(int index)
        {
            Assert.That(_wardrobe.SetHair(index), Is.False);
            Assert.That(_shortHair.activeSelf, Is.True);
            Assert.That(_longHair.activeSelf, Is.False);
        }

        GameObject AddPart(string name)
        {
            var part = new GameObject(name);
            part.transform.SetParent(_avatar.transform);
            return part;
        }

        static void SetOptions(SerializedProperty property, GameObject first, GameObject second)
        {
            property.arraySize = 2;
            property.GetArrayElementAtIndex(0).objectReferenceValue = first;
            property.GetArrayElementAtIndex(1).objectReferenceValue = second;
        }
    }
}
