using AICompanion.Core;
using NUnit.Framework;
using UnityEngine;

namespace AICompanion.Tests.EditMode
{
    /// <summary>JUH-259: the lighting switch, the lit look's lights and shadow, and the GPU normal map's kernel and format.</summary>
    public sealed class RoomLitLightingTests
    {
        // --- The switch ---

        [Test]
        public void Choose_DefaultsToTheNewLight_SinceJussiApprovedIt()
        {
            Assert.AreEqual(RoomLightingMode.Lit, RoomLightingChoice.Default);
            Assert.AreEqual(RoomLightingMode.Lit, RoomLightingChoice.Choose(new string[0], null));
            Assert.AreEqual(RoomLightingMode.Lit, RoomLightingChoice.Choose(null, string.Empty));
            Assert.AreEqual(RoomLightingMode.Lit, RoomLightingChoice.Choose(new[] { "Happi.exe", "--ribbon-ui" }, "nonsense"));
        }

        [Test]
        public void Choose_TheOldLightStaysOneSwitchAway()
        {
            // Saved by the room's button or the L key, or asked for at launch.
            Assert.AreEqual(RoomLightingMode.Layers, RoomLightingChoice.Choose(new string[0], RoomLightingChoice.Save(RoomLightingMode.Layers)));
            Assert.AreEqual(RoomLightingMode.Layers, RoomLightingChoice.Choose(new[] { "--room-lighting=layers" }, null));
        }

        [Test]
        public void Choose_TheFlagWinsOverTheSavedSwitch()
        {
            Assert.AreEqual(RoomLightingMode.Lit, RoomLightingChoice.Choose(new[] { "--room-lighting=lit" }, "layers"));
            Assert.AreEqual(RoomLightingMode.Layers, RoomLightingChoice.Choose(new[] { "--room-lighting=old" }, "lit"));
            Assert.AreEqual(RoomLightingMode.Lit, RoomLightingChoice.Choose(new[] { "--room-lighting", "new" }, null));
            Assert.AreEqual(RoomLightingMode.Lit, RoomLightingChoice.Choose(new[] { "--ribbon-ui" }, "lit"));
            // A bad flag value falls back to the saved switch.
            Assert.AreEqual(RoomLightingMode.Lit, RoomLightingChoice.Choose(new[] { "--room-lighting=bright" }, "lit"));
        }

        [Test]
        public void Toggle_GoesBackAndForth_AndSavesWhatItReads()
        {
            Assert.AreEqual(RoomLightingMode.Lit, RoomLightingChoice.Toggle(RoomLightingMode.Layers));
            Assert.AreEqual(RoomLightingMode.Layers, RoomLightingChoice.Toggle(RoomLightingMode.Lit));
            foreach (RoomLightingMode mode in System.Enum.GetValues(typeof(RoomLightingMode)))
            {
                RoomLightingMode read;
                Assert.IsTrue(RoomLightingChoice.TryParse(RoomLightingChoice.Save(mode), out read));
                Assert.AreEqual(mode, read);
            }
        }

        [Test]
        public void ShaderFor_TheLayersKeepTheDefaultUiShader_TheLitLookUsesHerRoomLit()
        {
            Assert.IsNull(RoomLightingChoice.ShaderFor(RoomLightingMode.Layers));
            Assert.AreEqual("Happi/UI/HerRoomLit", RoomLightingChoice.ShaderFor(RoomLightingMode.Lit));
            Assert.IsTrue(RoomLightingChoice.UsesShadeLayers(RoomLightingMode.Layers));
            Assert.IsFalse(RoomLightingChoice.UsesShadeLayers(RoomLightingMode.Lit));
        }

        [Test]
        public void Shaders_AreInResources_UnderTheirNames()
        {
            var lit = Resources.Load<Shader>(RoomLightingChoice.LitShaderResource);
            Assert.IsNotNull(lit, "Resources/HerRoomLit.shader");
            Assert.AreEqual(RoomLightingChoice.LitShader, lit.name);
            Assert.IsNotNull(Resources.Load<Shader>(RoomLightingChoice.NormalsShaderResource), "Resources/HerRoomNormals.shader");
            Assert.IsNotNull(Resources.Load<Shader>(RoomLightingChoice.ShadowShaderResource), "Resources/HerRoomShadow.shader");
        }

        // --- The lights ---

        [Test]
        public void Lamp_IsOnlyOnInTheEvening_AtTheShade()
        {
            var noon = RoomLitLights.Lamp(RoomClock.AtHour(12.5f));
            Assert.IsFalse(noon.On);
            var evening = RoomLitLights.Lamp(RoomClock.AtHour(21.5f));
            Assert.IsTrue(evening.On);
            Assert.AreEqual(RoomLighting.LampShade.x, evening.Position.x, 1e-5f);
            Assert.AreEqual(RoomLighting.LampShade.y, evening.Position.y, 1e-5f);
            Assert.Greater(evening.Position.z, 0f);
        }

        [Test]
        public void Sun_ShinesByDay_AndMovesWithTheClock()
        {
            Assert.IsFalse(RoomLitLights.Sun(21.5f).On);
            var morning = RoomLitLights.Sun(8f);
            var evening = RoomLitLights.Sun(18f);
            Assert.IsTrue(morning.On);
            Assert.IsTrue(evening.On);
            // The beam leans right in the morning, so the sun is left of the window's middle; then it crosses over.
            Assert.Less(morning.Position.x, evening.Position.x);
        }

        [Test]
        public void Ambient_IsDarkerAndBluerAtNight()
        {
            var day = RoomLitLights.Ambient(RoomClock.AtHour(12.5f), 12.5f);
            var night = RoomLitLights.Ambient(RoomClock.AtHour(21.5f), 21.5f);
            Assert.Greater(day.grayscale, night.grayscale);
            Assert.Greater(night.b, night.r);
            Assert.AreEqual(1f, night.a);
        }

        [Test]
        public void Falloff_IsFullAtTheLight_AndGoneAtItsRadius()
        {
            Assert.AreEqual(1f, RoomLitLights.Falloff(0f, 0.5f), 1e-5f);
            Assert.AreEqual(0f, RoomLitLights.Falloff(0.5f, 0.5f), 1e-5f);
            Assert.AreEqual(0f, RoomLitLights.Falloff(0.9f, 0.5f), 1e-5f);
            Assert.Greater(RoomLitLights.Falloff(0.1f, 0.5f), RoomLitLights.Falloff(0.3f, 0.5f));
        }

        [Test]
        public void Main_IsTheLampAtNight_AndTheSunByDay()
        {
            RoomPointLight main;
            Assert.IsTrue(RoomLitLights.Main(RoomLitLights.Lamp(RoomClock.AtHour(21.5f)), RoomLitLights.Sun(21.5f), out main));
            Assert.AreEqual(RoomLitLights.LampHeight, main.Position.z, 1e-5f);
            Assert.IsTrue(RoomLitLights.Main(RoomLitLights.Lamp(RoomClock.AtHour(8f)), RoomLitLights.Sun(8f), out main));
            Assert.AreEqual(RoomLitLights.SunHeight, main.Position.z, 1e-5f);
            // At midday nothing throws a shadow: the day looks like the layers.
            Assert.IsFalse(RoomLitLights.Main(RoomLitLights.Lamp(RoomClock.AtHour(12.5f)), RoomLitLights.Sun(12.5f), out main));
        }

        [Test]
        public void Midday_MatchesTheLayers()
        {
            // Jussi: daytime keeps the old look's warmth and colour. With the lamp off, the ambient
            // is the layers' own result (the tint, then the night shade's navy at its alpha), and
            // the sun adds nothing at midday.
            foreach (var hour in new[] { 8f, 12.5f, 18f })
            {
                var clock = RoomClock.AtHour(hour);
                var layers = Color.Lerp(clock.Tint, RoomLitLights.NightShade, RoomLighting.Shade(clock.Tint));
                var ambient = RoomLitLights.Ambient(clock, hour);
                Assert.AreEqual(layers.r, ambient.r, 1e-4f, "at " + hour);
                Assert.AreEqual(layers.g, ambient.g, 1e-4f, "at " + hour);
                Assert.AreEqual(layers.b, ambient.b, 1e-4f, "at " + hour);
            }

            Assert.IsFalse(RoomLitLights.Sun(12.5f).On);
            Assert.AreEqual(0f, RoomLitLights.SunStrength(12f));
            Assert.AreEqual(0f, RoomLitLights.SunStrength(14f));
        }

        [Test]
        public void LowSun_ShinesInTheMorningAndEvening_NotAtNight()
        {
            Assert.Greater(RoomLitLights.SunStrength(8f), 0.8f);
            Assert.Greater(RoomLitLights.SunStrength(18f), 0.8f);
            Assert.AreEqual(0f, RoomLitLights.SunStrength(5f));
            Assert.AreEqual(0f, RoomLitLights.SunStrength(21.5f));
            // Morning gold, evening orange.
            Assert.Greater(RoomLitLights.Sun(8f).Color.b, RoomLitLights.Sun(18f).Color.b);
        }

        [Test]
        public void SolarSun_FadesAtLocalDawnAndDusk()
        {
            var solar = RoomDaylight.ForDate(new System.DateTime(2026, 12, 21),
                60.17, 24.94, System.TimeSpan.FromHours(2));
            var rise = (float)solar.SunriseHour;
            var set = (float)solar.SunsetHour;
            var dawn = RoomLitLights.Sun(solar, rise + 0.5f, out var dawnArtHour);
            var dusk = RoomLitLights.Sun(solar, set - 0.5f, out var duskArtHour);

            Assert.That(RoomLitLights.Sun(solar, rise - 0.01f, out _).Intensity, Is.Zero);
            Assert.That(RoomLitLights.Sun(solar, set + 0.01f, out _).Intensity, Is.Zero);
            Assert.That(RoomLitLights.Sun(solar, rise + 0.01f, out _).Intensity, Is.LessThan(dawn.Intensity));
            Assert.That(RoomLitLights.Sun(solar, set - 0.01f, out _).Intensity, Is.LessThan(dusk.Intensity));
            Assert.That(dawn.Intensity, Is.GreaterThan(0f));
            Assert.That(dusk.Intensity, Is.GreaterThan(0f));
            Assert.That(dawnArtHour, Is.LessThan(duskArtHour));
            Assert.That(dawn.Color.b, Is.GreaterThan(dusk.Color.b));
            Assert.That(RoomLitLights.Sun(solar, (rise + set) * 0.5f, out _).Intensity, Is.Zero);
        }

        [Test]
        public void SolarSun_StaysOffInPolarNight()
        {
            var solar = RoomDaylight.ForDate(new System.DateTime(2026, 12, 21),
                78, 16, System.TimeSpan.FromHours(1));
            Assert.That(solar.PolarNight, Is.True);
            Assert.That(RoomLitLights.Sun(solar, 8f, out _).Intensity, Is.Zero);
            Assert.That(RoomLitLights.Sun(solar, 18f, out _).Intensity, Is.Zero);
        }

        [Test]
        public void SolarSun_KeepsItsEveningPoseThroughAMidnightSunset()
        {
            var date = new System.DateTime(2026, 6, 21);
            var zone = System.TimeSpan.FromHours(3);
            var today = RoomDaylight.ForDate(date, 65.5, 25.7, zone);
            var tomorrow = RoomDaylight.ForDate(date.AddDays(1), 65.5, 25.7, zone);
            Assert.That(today.SunsetHour, Is.GreaterThan(24d));

            var before = RoomLitLights.Sun(today, 23.99f, out var beforeArtHour);
            var after = RoomLitLights.Sun(tomorrow, 0.01f, out var afterArtHour);
            Assert.That(before.Intensity, Is.GreaterThan(0f));
            Assert.That(after.Intensity, Is.EqualTo(before.Intensity).Within(0.01f));
            Assert.That(afterArtHour, Is.EqualTo(beforeArtHour).Within(0.03f));
            Assert.That(RoomLitLights.Sun(tomorrow, (float)today.SunsetHour - 23.99f, out _).Intensity, Is.Zero);
        }

        [Test]
        public void SunPatch_ReachesAcrossTheFloorWhenLow_AndLeansAwayFromTheSun()
        {
            Vector2 near, far;
            float w0, w1;
            RoomLitLights.SunPatch(12.5f, out near, out far, out w0, out w1);
            var noon = Vector2.Distance(near, far);
            RoomLitLights.SunPatch(18f, out near, out far, out w0, out w1);
            Assert.Greater(Vector2.Distance(near, far), noon + 0.2f);
            Assert.Greater(far.y, 0.85f, "reaches across the floor");
            Assert.Less(far.x, near.x, "evening: leans left");
            Assert.AreEqual(RoomLighting.FloorTop, near.y, 1e-5f);
            Assert.Greater(w1, w0);
            RoomLitLights.SunPatch(8f, out near, out far, out w0, out w1);
            Assert.Greater(far.x, near.x, "morning: leans right");
        }

        [Test]
        public void Shadow_IsLongUnderALowSun_AndPointsAwayFromTheWindow()
        {
            var lamp = RoomLitLights.Lamp(RoomClock.AtHour(21.5f));
            var evening = RoomLitLights.Sun(18f);
            var morning = RoomLitLights.Sun(8f);
            Assert.Greater(evening.Shadow, lamp.Shadow * 2f);
            Assert.Greater(morning.Shadow, lamp.Shadow * 2f);
            // The sun comes through the window at the top: the shadow points down the picture,
            // to the left in the evening and to the right in the morning.
            var feet = new Vector2(0.45f, 0.5f);
            var eveningAngle = RoomLitLights.ShadowAngle(feet, new Vector2(evening.Position.x, evening.Position.y));
            var morningAngle = RoomLitLights.ShadowAngle(feet, new Vector2(morning.Position.x, morning.Position.y));
            Assert.Less(evening.Position.y, RoomLighting.FloorTop);
            Assert.Less(eveningAngle, 0f);
            Assert.Greater(morningAngle, 0f);
            Assert.Less(Mathf.Abs(eveningAngle), 90f);
            Assert.Less(Mathf.Abs(morningAngle), 90f);
        }

        [Test]
        public void ShadowAngle_PointsAwayFromTheLight()
        {
            // Light straight behind her (up the picture): the flipped shadow points straight at you.
            Assert.AreEqual(0f, RoomLitLights.ShadowAngle(new Vector2(0.5f, 0.6f), new Vector2(0.5f, 0.2f)), 1e-3f);
            // Light to her left: the shadow turns to the right (counter-clockwise for a shadow pointing down).
            Assert.AreEqual(90f, RoomLitLights.ShadowAngle(new Vector2(0.6f, 0.5f), new Vector2(0.2f, 0.5f)), 1e-3f);
            Assert.AreEqual(-90f, RoomLitLights.ShadowAngle(new Vector2(0.2f, 0.5f), new Vector2(0.6f, 0.5f)), 1e-3f);
        }

        [Test]
        public void ShadowAlpha_IsNoneWithoutLight_AndFaintsWithDistance()
        {
            Assert.AreEqual(0f, RoomLitLights.ShadowAlpha(RoomLitLights.Sun(23f), new Vector2(0.5f, 0.5f)));
            var lamp = RoomLitLights.Lamp(RoomClock.AtHour(21.5f));
            var near = RoomLitLights.ShadowAlpha(lamp, new Vector2(0.36f, 0.35f));
            var far = RoomLitLights.ShadowAlpha(lamp, new Vector2(0.9f, 0.9f));
            Assert.Greater(near, far);
            Assert.LessOrEqual(near, 0.5f);
        }

        // --- The normal maps ---

        [Test]
        public void Descriptor_KeepsTheArtsSize_LinearRgbaWithMips()
        {
            var shell = RoomNormalMap.Descriptor(1024, 1024);
            Assert.AreEqual(1024, shell.width);
            Assert.AreEqual(1024, shell.height);
            Assert.AreEqual(RenderTextureFormat.ARGB32, shell.colorFormat);
            Assert.IsFalse(shell.sRGB, "normals are vectors, not colours");
            Assert.IsTrue(shell.useMipMap);
            Assert.IsTrue(shell.autoGenerateMips);
            Assert.AreEqual(0, shell.depthBufferBits);

            var frame = RoomNormalMap.Descriptor(256, 256);
            Assert.AreEqual(256, frame.width);
            Assert.AreEqual(256, frame.height);
        }

        [Test]
        public void Size_IsCappedKeepingTheAspect()
        {
            Assert.AreEqual(new Vector2Int(300, 120), RoomNormalMap.Size(300, 120));
            Assert.AreEqual(new Vector2Int(1024, 512), RoomNormalMap.Size(2048, 1024));
            Assert.AreEqual(new Vector2Int(1, 1), RoomNormalMap.Size(0, -3));
        }

        // --- Made once, and only for Her Room ---

        [Test]
        public void Cache_MakesEachMapOnce_AcrossManyFrames()
        {
            var made = 0;
            var cache = new RoomNormalCache<string>(source => { made++; return "normals of " + source; });
            // 85 pictures (shell, furniture, character frames), asked for every frame for 600 frames.
            var pictures = new object[85];
            for (var i = 0; i < pictures.Length; i++)
                pictures[i] = new object();
            for (var frame = 0; frame < 600; frame++)
            {
                for (var i = 0; i < pictures.Length; i++)
                    Assert.IsNotNull(cache.Get(pictures[i]));
            }

            Assert.AreEqual(85, made);
            Assert.AreEqual(85, cache.Made);
            Assert.AreEqual(85, cache.Count);
            Assert.AreSame(cache.Get(pictures[3]), cache.Get(pictures[3]));
        }

        [Test]
        public void Cache_ReopeningTheRoomMakesNoNewMaps()
        {
            // The room keeps its cache while it's closed; Open asks for the same pictures again.
            var cache = new RoomNormalCache<string>(source => "n");
            var shell = new object();
            var frame = new object();
            cache.Get(shell);
            cache.Get(frame);
            var before = RoomNormalCache<string>.TotalMade;
            cache.Get(shell);
            cache.Get(frame);
            Assert.AreEqual(2, cache.Made);
            Assert.AreEqual(before, RoomNormalCache<string>.TotalMade);
        }

        [Test]
        public void Cache_NoPictureNoMap_AndClearReleasesEveryMap()
        {
            var cache = new RoomNormalCache<string>(source => "n");
            Assert.IsNull(cache.Get(null));
            Assert.AreEqual(0, cache.Made);
            cache.Get(new object());
            cache.Get(new object());
            var released = 0;
            cache.Clear(map => released++);
            Assert.AreEqual(2, released);
            Assert.AreEqual(0, cache.Count);
        }

        [Test]
        public void NormalMaps_AreMadeOnlyByHerRoom_NeverByTheOverlay()
        {
            // The generator (the normals shader and the cache that runs it) is reached only from
            // Her Room's code; no overlay, avatar or other view can make a normal map.
            var allowed = new[] { "RoomLitLighting.cs", "HerRoomLitShading.cs", "HerRoomView.cs" };
            var scripts = System.IO.Path.Combine(Application.dataPath, "_Project/Scripts");
            var users = new System.Collections.Generic.List<string>();
            foreach (var file in System.IO.Directory.GetFiles(scripts, "*.cs", System.IO.SearchOption.AllDirectories))
            {
                var text = System.IO.File.ReadAllText(file);
                if (text.Contains("HerRoomLitShading") || text.Contains("RoomNormalCache") || text.Contains("NormalsShaderResource")
                    || text.Contains("HerRoomNormals") || text.Contains("HerRoomLit\""))
                    users.Add(System.IO.Path.GetFileName(file));
            }

            CollectionAssert.IsSubsetOf(users, allowed, "only Her Room may make normal maps");
            CollectionAssert.Contains(users, "HerRoomView.cs");

            // And Her Room's view itself is only added by the new UI's root, while the Ribbon is on (not by the overlay).
            var adders = new System.Collections.Generic.List<string>();
            foreach (var file in System.IO.Directory.GetFiles(scripts, "*.cs", System.IO.SearchOption.AllDirectories))
            {
                if (System.IO.File.ReadAllText(file).Contains("AddComponent<HerRoomView>"))
                    adders.Add(System.IO.Path.GetFileName(file));
            }

            CollectionAssert.AreEqual(new[] { "NewUiRoot.cs" }, adders);
        }

        static Color[] Picture(int size, System.Func<int, int, Color> at)
        {
            var pixels = new Color[size * size];
            for (var y = 0; y < size; y++)
            {
                for (var x = 0; x < size; x++)
                    pixels[y * size + x] = at(x, y);
            }

            return pixels;
        }

        [Test]
        public void NormalAt_AFlatPictureFacesOut()
        {
            var flat = Picture(9, (x, y) => new Color(0.5f, 0.5f, 0.5f, 1f));
            var n = RoomNormalMap.NormalAt(flat, 9, 9, 4, 4);
            Assert.AreEqual(0f, n.x, 1e-5f);
            Assert.AreEqual(0f, n.y, 1e-5f);
            Assert.AreEqual(1f, n.z, 1e-5f);
            var encoded = RoomNormalMap.Encode(n, 1f);
            Assert.AreEqual(new Color(0.5f, 0.5f, 1f, 1f), encoded);
        }

        [Test]
        public void NormalAt_BrighterToTheRight_LeansLeft_BrighterUp_LeansDown()
        {
            var right = Picture(9, (x, y) => new Color(x / 8f, x / 8f, x / 8f, 1f));
            var n = RoomNormalMap.NormalAt(right, 9, 9, 4, 4);
            Assert.Less(n.x, 0f);
            Assert.AreEqual(0f, n.y, 1e-5f);
            Assert.AreEqual(1f, n.magnitude, 1e-4f);

            var up = Picture(9, (x, y) => new Color(y / 8f, y / 8f, y / 8f, 1f));
            n = RoomNormalMap.NormalAt(up, 9, 9, 4, 4);
            Assert.Less(n.y, 0f);
            Assert.AreEqual(0f, n.x, 1e-5f);
        }

        [Test]
        public void NormalAt_ASilhouettesEdgeRoundsOutward()
        {
            // A white disc on transparency: on its right edge the normal leans right, on its top edge up.
            const int size = 33;
            var disc = Picture(size, (x, y) =>
            {
                var inside = (x - 16) * (x - 16) + (y - 16) * (y - 16) <= 10 * 10;
                return inside ? Color.white : new Color(1f, 1f, 1f, 0f);
            });
            var rightEdge = RoomNormalMap.NormalAt(disc, size, size, 25, 16);
            Assert.Greater(rightEdge.x, 0.2f);
            var topEdge = RoomNormalMap.NormalAt(disc, size, size, 16, 25);
            Assert.Greater(topEdge.y, 0.2f);
            var middle = RoomNormalMap.NormalAt(disc, size, size, 16, 16);
            Assert.AreEqual(1f, middle.z, 1e-4f);
        }

        // --- JUH-266: the wide room and the fireplace ---

        const float V2Aspect = 1494f / 1052f;

        [Test]
        public void Hearth_IsTheSameLightAsBefore_AsAPointLight()
        {
            // What PR #260 sent the shader directly: position (x, y, 0.12), radius 0.24, colour times intensity.
            var hearth = RoomLitLights.Hearth(RoomLayout.V2Hearth, 0.9f);
            Assert.AreEqual(new Vector4(RoomLayout.V2Hearth.x, RoomLayout.V2Hearth.y, 0.12f, 0.24f), hearth.PositionRadius);
            Assert.AreEqual(0.9f * 0.9f, hearth.ColorIntensity.x, 1e-5f);
            Assert.AreEqual(0.9f * 0.35f, hearth.ColorIntensity.y, 1e-5f);
            Assert.AreEqual(0.9f * 0.11f, hearth.ColorIntensity.z, 1e-5f);
            Assert.IsFalse(RoomLitLights.Hearth(RoomLayout.V2Hearth, 0f).On, "out");
        }

        [Test]
        public void Distance_IsMeasuredInRoomHeights_SoLightsAreRound()
        {
            var a = new Vector2(0.5f, 0.5f);
            // In the square v1 room it's the plain distance.
            Assert.AreEqual(Vector2.Distance(a, new Vector2(0.6f, 0.5f)), RoomLitLights.Distance(a, new Vector2(0.6f, 0.5f), 1f), 1e-6f);
            // In the wide room a step across is the aspect times longer than the same fraction down.
            Assert.AreEqual(0.1f * V2Aspect, RoomLitLights.Distance(a, new Vector2(0.6f, 0.5f), V2Aspect), 1e-5f);
            Assert.AreEqual(0.1f, RoomLitLights.Distance(a, new Vector2(0.5f, 0.6f), V2Aspect), 1e-5f);
            // So the same pixel distance across or down lights equally: 105.2 px is 0.0704 of the width, 0.1 of the height.
            var lamp = RoomLitLights.Lamp(RoomClock.AtHour(21.5f), new Vector2(0.5f, 0.5f));
            var across = RoomLitLights.AtFeet(lamp, new Vector2(0.5f + 105.2f / 1494f, 0.5f), V2Aspect);
            var down = RoomLitLights.AtFeet(lamp, new Vector2(0.5f, 0.6f), V2Aspect);
            Assert.AreEqual(down, across, 1e-3f);
        }

        [Test]
        public void Shadow_FallsAwayFromTheFire_OnlyNearIt()
        {
            var night = RoomClock.AtHour(21.5f);
            var lamp = RoomLitLights.Lamp(night, RoomLayout.V2Lamp);
            var sun = RoomLitLights.Sun(21.5f);
            var fire = RoomLitLights.Hearth(RoomLayout.V2Hearth, 0.92f);
            RoomPointLight main;

            // On the cushion by the hearth: the fire.
            var byTheHearth = RoomLayout.V2Point(1182, 621);
            Assert.IsTrue(RoomLitLights.Main(lamp, sun, fire, byTheHearth, V2Aspect, out main));
            Assert.AreEqual(RoomLitLights.HearthRadius, main.Radius, 1e-5f);
            Assert.AreEqual(RoomLitLights.HearthShadow, main.Shadow, 1e-5f);

            // Beside the bed, under the lamp: still the lamp.
            var byTheBed = RoomLayout.V2Point(300, 420);
            Assert.IsTrue(RoomLitLights.Main(lamp, sun, fire, byTheBed, V2Aspect, out main));
            Assert.AreEqual(RoomLitLights.LampRadius, main.Radius, 1e-5f);

            // With the fire out it's exactly the old choice.
            var outFire = RoomLitLights.Hearth(RoomLayout.V2Hearth, 0f);
            RoomPointLight old;
            RoomLitLights.Main(lamp, sun, out old);
            RoomLitLights.Main(lamp, sun, outFire, byTheHearth, V2Aspect, out main);
            Assert.AreEqual(old.Position, main.Position);
        }

        [Test]
        public void Shadow_DayTimeSunBeatsAWeakFire()
        {
            var lamp = RoomLitLights.Lamp(RoomClock.AtHour(8f), RoomLayout.V2Lamp);
            var sun = RoomLitLights.Sun(8f);
            var fire = RoomLitLights.Hearth(RoomLayout.V2Hearth, 0.05f);
            RoomPointLight main;
            RoomLitLights.Main(lamp, sun, fire, RoomLayout.V2Point(1182, 621), V2Aspect, out main);
            Assert.AreEqual(RoomLitLights.SunHeight, main.Position.z, 1e-5f);
        }

        [Test]
        public void RoomWidth_KeepsTheSavedSizeAsItsHeight()
        {
            // A roomy area: the saved 720 px is the height; the width follows the art.
            Assert.AreEqual(720f * V2Aspect, RoomWindowSize.Width(720f, 1900f, V2Aspect), 1e-3f);
            // A missing size falls back to 720 px tall (it used to become 720 px wide, 507 tall).
            Assert.AreEqual(RoomWindowSize.Default * V2Aspect, RoomWindowSize.Width(0f, 1900f, V2Aspect), 1e-3f);
            // The minimum is 480 px tall while the area allows it.
            Assert.AreEqual(RoomWindowSize.Min * V2Aspect, RoomWindowSize.Width(300f, 1900f, V2Aspect), 1e-3f);
            // A narrow area caps the width.
            Assert.AreEqual(600f, RoomWindowSize.Width(720f, 600f, V2Aspect), 1e-3f);
            // The square v1 room is unchanged.
            Assert.AreEqual(RoomWindowSize.Clamp(650f, 1000f), RoomWindowSize.Width(650f, 1000f, 1f), 1e-4f);
        }
    }
}
