using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;

using SoundFlow.Abstracts.Devices;
using SoundFlow.Backends.MiniAudio;
using SoundFlow.Enums;
using SoundFlow.Structs;

using VAC.Exceptions;

namespace VAC;

public static class App
{
    private static Thread? _inputThread;

    private static MiniAudioEngine? _engine;
    private static AudioCaptureDevice? _captureDevice;
    private static AudioFormat _audioFormat = new()
    {
        SampleRate = 16000,
        Channels = 1,
        Format = SampleFormat.F32
    };

    private static readonly float _speechThreshold = 0.006f;
    private static readonly TimeSpan _silenceHoldTime = TimeSpan.FromMilliseconds(500);

    private static readonly Stopwatch _speechTimer = new();

    private static double _recordedSeconds = 0;
    private static double _countedSeconds = 0;
    private static bool _recording = false;
    private static bool _editing = false;
    
    private static bool _exited = false;

    public static void Launch()
    {
        _engine = new MiniAudioEngine() ?? 
            throw new NotInitializedException("Audio engine not initialized!");

        ChangeDevice(AskForDevice());

        if (_captureDevice == null)
            throw new NotInitializedException("Capture device is not initialized!");

        _inputThread = new Thread(() => { while (!_exited) InputThreadLogic();});

        _inputThread.Start();

        PrintMenu();

        while (!_exited)
        {
            Thread.Sleep(500);

            if (!_editing)
                PrintMenu();
        }
    }

    private static void PrintMenu()
    {
        Console.Clear();
        Console.Write(GetMenuText());
    }

    private static void InputThreadLogic()
    {
        ConsoleKeyInfo keyInfo = Console.ReadKey();

        switch (keyInfo.Key)
        {
            case ConsoleKey.E:
                if (!_recording)
                {
                    _editing = true;

                    while (true)
                    {
                        Console.Clear();
                        Console.Write("Enter what percentage to take from the recording duration: ");

                        if (int.TryParse(Console.ReadLine(), out int percentage))
                        {
                            if (percentage >= 0) 
                            {
                                _countedSeconds = _countedSeconds / 100 * percentage;
                                break;
                            }
                        }
                    }

                    _editing = false;

                    PrintMenu();
                }

                break;

            case ConsoleKey.D:
                if (!_recording) 
                {
                    _editing = true;
                    ChangeDevice(AskForDevice());
                }

                _editing = false;

                break;
            
            case ConsoleKey.Spacebar:
                _recording = !_recording;

                if (!_recording) 
                    if (_captureDevice != null) 
                    { 
                        _captureDevice.Stop();
                    }
                    else
                        throw new NotInitializedException("Capture device is not initialized!");
                else
                {
                    StartRecording();
                }

                break;
            
            case ConsoleKey.Q:
                if (!_recording)
                {
                    _inputThread?.Interrupt();
                    
                    if (_captureDevice != null) 
                    {
                        if (_captureDevice.IsRunning)
                            _captureDevice.Stop();

                        _captureDevice.Dispose();
                    }

                    _exited = true;
                }

                break;
        }
    }

    private static void StartRecording()
    {
        if (_engine == null)
            throw new NotInitializedException("Audio engine is not initialized!");

        if (_captureDevice == null)
            throw new NotInitializedException("Capture device is not initialized!");
        
        bool isSpeaking = false;
        var lastVoiceDetected = DateTime.MinValue;

        _captureDevice.OnAudioProcessed += (samples, capability) =>
        {
            double sumSquares = 0;
            for (int i = 0; i < samples.Length; i++)
                sumSquares += samples[i] * samples[i];

            float rms = (float)Math.Sqrt(sumSquares / samples.Length);

            var now = DateTime.UtcNow;

            if (rms >= _speechThreshold)
            {
                lastVoiceDetected = now;

                if (!isSpeaking)
                {
                    isSpeaking = true;
                    _speechTimer.Restart();
                }
            }
            else if (isSpeaking && (now - lastVoiceDetected) > _silenceHoldTime)
            {
                isSpeaking = false;
                _speechTimer.Stop();

                _recordedSeconds += _speechTimer.Elapsed.TotalSeconds;
                _countedSeconds += _speechTimer.Elapsed.TotalSeconds;

                _speechTimer.Reset();
            }
        };

        _captureDevice.Start();
    }

    private static string GetMenuText()
    {
        string formatedCounted = FormatSeconds((int)_countedSeconds);
        string formatedRecorded = FormatSeconds((int)_recordedSeconds);

        return (_recording ? "Recording is running!" : "Stopped!") + 
            $"\n{(formatedCounted.IsWhiteSpace() ? "None" : formatedCounted)} of {(formatedRecorded.IsWhiteSpace() ? "None" : formatedRecorded)} is counted.\n\n" +
            "space: recording on/off\n" +
            "e: counted seconds\n" +
            "d: change capture device\n" +
            "q: quit program\n\n";
    }

    private static string FormatSeconds(int rawSeconds)
    {
        int hours = rawSeconds / 3600;
        int minutes = (rawSeconds - hours * 3600) / 60;
        int seconds = rawSeconds % 60;

        return ((hours > 0 ? $"{hours}h " : "") + 
            (minutes > 0 ? $"{minutes}m " : "") + 
            (seconds > 0 ? $"{seconds}s " : "")).Trim();
    }

    private static void ChangeDevice(DeviceInfo device)
    {
        if (_engine == null)
            throw new NotInitializedException("Audio engine is not initialized!");
        if (_captureDevice != null) 
        {
            if (_captureDevice.IsRunning)
                _captureDevice.Stop();

            _captureDevice.Dispose();
        }

        _captureDevice = _engine.InitializeCaptureDevice(device, _audioFormat) ?? 
            throw new NotInitializedException("Capture device is not initialized!");
    }

    private static DeviceInfo AskForDevice()
    {
        while (true) 
        {
            Console.Clear();

            List<DeviceInfo> devices = GetDevices();

            string question = "";

            for (int i = 0; i < devices.Count; i++)
                question += $"{i + 1}) {devices[i].Name}\n";

            question += "\nChoose audio device: ";

            Console.Write(question);

            if (int.TryParse(Console.ReadLine(), out int result))
            {
                if (result > 0 && result <= devices.Count)
                    return devices[--result];
            }
        }
    }

    private static List<DeviceInfo> GetDevices()
    {
        List<DeviceInfo> deviceList = [];

        if (_engine == null)
            throw new NotInitializedException("Audio engine is not initialized!");

        _engine.UpdateAudioDevicesInfo();
        
        if (_engine != null)
            deviceList = [.. _engine.CaptureDevices];
        
        if (deviceList.Count < 1)
            throw new NoCaptureDeviceFoundException();

        return deviceList;
    } 
}