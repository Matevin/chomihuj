using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Chomik;

internal record Frame(string ResourceName, int Delay);

internal sealed class Animations
{
    private readonly Dictionary<string, Frame[]> animations = new();

    public Animations()
    {
        using var reader = new StreamReader(AssetResources.Open("anims.cfg"));
        string[] lines = reader.ReadToEnd().Split('\n')
            .Select(line => line.Trim())
            .Where(line => line.Length > 0 && !line.StartsWith('#'))
            .ToArray();

        for (int i = 0; i < lines.Length;)
        {
            string name = lines[i++];
            if (!name.StartsWith("Anim") || i >= lines.Length ||
                !int.TryParse(lines[i++], out int count) || count < 0 || count > lines.Length - i)
                throw new InvalidDataException($"Invalid animation: {name}");

            var frames = new Frame[count];
            for (int j = 0; j < count; j++)
            {
                string[] parts = lines[i++].Split((char[]?)null,
                    StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length != 2 || !int.TryParse(parts[1], out int delay) || delay <= 0)
                    throw new InvalidDataException($"Invalid frame in {name}");
                if (!AssetResources.Exists(parts[0]))
                    throw new FileNotFoundException($"Missing frame in {name}", parts[0]);
                frames[j] = new Frame(parts[0], delay);
            }
            if (count > 0)
                animations.Add(name, frames);
        }

        if (!Has("AnimMainIdle"))
            throw new InvalidDataException("AnimMainIdle is required.");
    }

    public bool Has(string name) => animations.ContainsKey(name);

    public Frame[] this[string name] =>
        animations.TryGetValue(name, out var frames) ? frames : animations["AnimMainIdle"];

    public string[] IdleNames => animations.Keys
        .Where(name => name.StartsWith("AnimIdle") && int.TryParse(name[8..], out _))
        .ToArray();

    public IEnumerable<string> Names => animations.Keys;

    public IEnumerable<string> FrameNames => animations
        .OrderBy(entry => entry.Key == "AnimMainIdle" ? 0 :
            entry.Key.StartsWith("AnimCharacterMove") ? 1 :
            entry.Key.StartsWith("AnimDragFile") || entry.Key.StartsWith("AnimMusic") ? 2 : 3)
        .SelectMany(entry => entry.Value)
        .Select(frame => frame.ResourceName)
        .Distinct();
}

internal sealed class AnimationPlayer
{
    private readonly Animations animations;
    private readonly Random random = new();
    private int index;
    private int loops;
    private bool holdingCharacter;
    private bool holdingFiles;
    private bool dropSucceeded;
    private bool music;

    public string State { get; private set; } = "AnimMainIdle";

    public AnimationPlayer(Animations animations) => this.animations = animations;

    public void Play(string name)
    {
        State = animations.Has(name) ? name : "AnimMainIdle";
        index = 0;
    }

    public Frame NextFrame()
    {
        if (index >= animations[State].Length)
            Play(NextState());
        return animations[State][index++];
    }

    public void BeginMove()
    {
        holdingCharacter = true;
        Play("AnimCharacterMoveStart");
    }

    public void EndMove()
    {
        holdingCharacter = false;
        if (State is "AnimCharacterMoveStart" or "AnimCharacterMoving")
            Play("AnimCharacterMoveFinish");
    }

    public void BeginFileDrag()
    {
        holdingFiles = true;
        dropSucceeded = false;
        Play("AnimDragFileStart");
    }

    public void EndFileDrag(bool succeeded)
    {
        holdingFiles = false;
        dropSucceeded = succeeded;
    }

    public bool SetMusic(bool enabled)
    {
        if (enabled == music)
            return false;
        music = enabled;
        if (enabled && (State.StartsWith("AnimIdle") || State == "AnimMainIdle" ||
                        State.StartsWith("AnimTyping")))
        {
            Play("AnimMusicStart");
            return true;
        }
        if (!enabled && State is ("AnimMusicStart" or "AnimMusicLoop"))
        {
            Play("AnimMusicFinish");
            return true;
        }
        return false;
    }

    public void Screenshot()
    {
        Play("AnimScreenshotFinish");
    }

    private string NextState()
    {
        switch (State)
        {
            case "AnimCharacterMoveStart":
            case "AnimCharacterMoving":
                return holdingCharacter ? "AnimCharacterMoving" : "AnimCharacterMoveFinish";
            case "AnimDragFileStart":
            case "AnimDragFileProcessing":
                if (holdingFiles)
                    return "AnimDragFileProcessing";
                return dropSucceeded ? "AnimDragFileFinish" : "AnimDragFileCancel";
            case "AnimMusicStart":
            case "AnimMusicLoop":
                return music ? "AnimMusicLoop" : "AnimMusicFinish";
            case "AnimTypingStart":
                return "AnimTyping";
            case "AnimTyping":
                return --loops > 0 ? State : "AnimTypingStop";
            case "AnimMainIdle":
                return music ? "AnimMusicStart" : ChooseIdle();
        }
        if (State.StartsWith("AnimIdleStart"))
            return "AnimIdleLoop" + State[13..];
        if (State.StartsWith("AnimIdleLoop"))
            return --loops > 0 ? State : "AnimIdleFinish" + State[12..];
        return music ? "AnimMusicStart" : "AnimMainIdle";
    }

    private string ChooseIdle()
    {
        double chance = random.NextDouble();
        if (chance < 0.05)
        {
            loops = random.Next(1, 11);
            return "AnimTypingStart";
        }
        if (chance < 0.20)
        {
            loops = random.Next(1, 11);
            return "AnimIdleStart" + random.Next(1, 4);
        }
        if (chance < 0.30)
            return "AnimScreenshotFinish";
        string[] idles = animations.IdleNames;
        if (chance < 0.80 && idles.Length > 0)
            return idles[random.Next(idles.Length)];
        return "AnimMainIdle";
    }
}
