import unittest

from rig_motion_video import video_frames


class VideoTimingTests(unittest.TestCase):
    def test_motion_stays_aligned_with_audio(self):
        ticks = range(1, 1201)
        for fps in (24, 25, 30, 50, 60, 120):
            with self.subTest(fps=fps):
                frames = list(video_frames(ticks, fps))
                self.assertEqual(len(frames), 20 * fps)
                self.assertEqual(frames[-1], 1200)
                for n, tick in enumerate(frames, 1):
                    self.assertLessEqual(abs(tick / 60 - n / fps), 1 / 120 + 1e-8)
                second_voice = next(i for i, t in enumerate(frames, 1) if t >= 630)
                self.assertAlmostEqual(second_voice / fps, 10.5, delta=1 / fps)

    def test_default_rate_keeps_the_same_frames(self):
        self.assertEqual(list(video_frames(range(1, 121), 30)), list(range(2, 121, 2)))
