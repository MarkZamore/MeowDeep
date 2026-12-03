using System;
using System.Diagnostics;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace MeowDeep.Tests
{
    public sealed class SoundDeviceTests
    {
        [Test]
        public void TheRingKeepsOrderAcrossItsEndAndDropsWhatDoesNotFit()
        {
            var ring = new SampleRing(4);
            Assert.AreEqual(3, ring.Write(new float[] { 1, 2, 3 }, 3));
            var read = new float[4];
            Assert.AreEqual(2, ring.Read(read, 2));
            CollectionAssert.AreEqual(new float[] { 1, 2 }, read.Take(2));
            // Wraps over the end of the buffer; the fifth sample has no room and is dropped.
            Assert.AreEqual(3, ring.Write(new float[] { 4, 5, 6, 7 }, 4));
            Assert.AreEqual(4, ring.Count);
            Assert.AreEqual(4, ring.Read(read, 8));
            CollectionAssert.AreEqual(new float[] { 3, 4, 5, 6 }, read);
            Assert.AreEqual(0, ring.Count);
            Assert.AreEqual(0, ring.Read(read, 4));

            ring.Write(new float[] { 8, 9, 10 }, 3);
            ring.Skip(2);
            Assert.AreEqual(1, ring.Read(read, 4));
            Assert.AreEqual(10f, read[0]);
            ring.Skip(5);
            Assert.AreEqual(0, ring.Count);
        }

        [Test]
        public void AChosenDeviceCountsOnlyWhileItIsConnected()
        {
            var connected = new[] { "USB Mic", "Headset" };
            Assert.AreEqual("Headset", SoundDevices.Resolve("Headset", connected));
            Assert.IsNull(SoundDevices.Resolve("Webcam", connected));
            Assert.IsNull(SoundDevices.Resolve("", connected));
            Assert.IsNull(SoundDevices.Resolve("Headset", null));
        }

        [Test]
        public void TheChoiceCyclesFromDefaultThroughEveryDevice()
        {
            var connected = new[] { "A", "B" };
            Assert.AreEqual("A", SoundDevices.Next("", connected));
            Assert.AreEqual("B", SoundDevices.Next("A", connected));
            Assert.AreEqual("", SoundDevices.Next("B", connected));
            // A device that was unplugged starts the cycle again.
            Assert.AreEqual("A", SoundDevices.Next("Gone", connected));
            Assert.AreEqual("", SoundDevices.Next("", Array.Empty<string>()));
        }

        [Test]
        public void TheGameUsesAsManyChannelsAsTheSpeakerMode()
        {
            Assert.AreEqual(2, SpeakerRoute.Channels(AudioSpeakerMode.Stereo));
            Assert.AreEqual(1, SpeakerRoute.Channels(AudioSpeakerMode.Mono));
            Assert.AreEqual(6, SpeakerRoute.Channels(AudioSpeakerMode.Mode5point1));
            Assert.AreEqual(3, Wasapi.ChannelMask(2));
        }

        [Test]
        public void WindowsListsSpeakersAndTheFirstOnePlays()
        {
            if (!Wasapi.Supported) Assert.Ignore("WASAPI exists only on Windows.");
            var speakers = Wasapi.Speakers();
            foreach (var device in speakers)
            {
                Assert.IsNotEmpty(device.id);
                Assert.IsNotNull(device.name);
            }
            if (speakers.Count == 0) Assert.Ignore("No active speakers on this machine.");

            var output = new WasapiOutput(speakers[0].id, 48000, 2);
            try
            {
                var silence = new float[512 * 2];
                var clock = Stopwatch.StartNew();
                while (!output.Live && !output.Failed && clock.ElapsedMilliseconds < 3000)
                {
                    output.Write(silence);
                    System.Threading.Thread.Sleep(5);
                }
                Assert.IsFalse(output.Failed, output.Failure);
                Assert.IsTrue(output.Live, "The stream did not start within three seconds.");
            }
            finally { output.Dispose(); }
        }
    }
}
