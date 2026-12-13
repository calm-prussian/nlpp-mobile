#!/usr/bin/env swift

import AVFoundation
import AudioToolbox
import Foundation

enum RenderError: Error, CustomStringConvertible {
    case usage
    case invalidDuration(Double)
    case invalidMidi(String)
    case renderStatus(String)

    var description: String {
        switch self {
        case .usage:
            return "usage: LovePlusMidiRenderer.swift INPUT.mid BANK.sf2 OUTPUT.wav [tail-seconds] [initial-program] [initial-bank]"
        case .invalidDuration(let value):
            return "MIDI sequence has invalid duration \(value)"
        case .invalidMidi(let value):
            return "MIDI sequence is unsupported: \(value)"
        case .renderStatus(let value):
            return "offline audio render failed: \(value)"
        }
    }
}

struct MidiTrackPatch {
    let program: Int
    let bank: Int
}

func readVariableLength(_ bytes: [UInt8], _ position: inout Int, _ end: Int) throws -> Int {
    var value = 0
    for _ in 0..<4 {
        guard position < end else {
            throw RenderError.invalidMidi("truncated variable-length integer")
        }
        let byte = bytes[position]
        position += 1
        value = (value << 7) | Int(byte & 0x7f)
        if byte & 0x80 == 0 {
            return value
        }
    }
    throw RenderError.invalidMidi("variable-length integer exceeds four bytes")
}

func readBigEndian(_ bytes: [UInt8], _ position: Int, _ count: Int) throws -> Int {
    guard position >= 0 && count > 0 && position + count <= bytes.count else {
        throw RenderError.invalidMidi("truncated big-endian value")
    }
    var value = 0
    for byte in bytes[position..<(position + count)] {
        value = (value << 8) | Int(byte)
    }
    return value
}

/// Read the static patch selected by each generated LovePlus MIDI track.
///
/// The source BCSEQ model assigns one channel and one SoundFont patch to each
/// BGM_004 track. AVAudioUnitSampler is monotimbral, so every track needs its
/// own sampler loaded with this patch before AVAudioSequencer starts.
func readTrackPatches(
    midi: URL,
    fallbackProgram: Int,
    fallbackBank: Int
) throws -> [MidiTrackPatch] {
    let bytes = [UInt8](try Data(contentsOf: midi))
    guard bytes.count >= 14 && Array(bytes[0..<4]) == Array("MThd".utf8) else {
        throw RenderError.invalidMidi("missing MThd header")
    }
    let headerLength = try readBigEndian(bytes, 4, 4)
    guard headerLength >= 6 && 8 + headerLength <= bytes.count else {
        throw RenderError.invalidMidi("invalid MThd length")
    }
    let trackCount = try readBigEndian(bytes, 10, 2)
    var position = 8 + headerLength
    var patches: [MidiTrackPatch] = []
    for trackIndex in 0..<trackCount {
        guard position + 8 <= bytes.count &&
                Array(bytes[position..<(position + 4)]) == Array("MTrk".utf8) else {
            throw RenderError.invalidMidi("track \(trackIndex) is missing MTrk")
        }
        let length = try readBigEndian(bytes, position + 4, 4)
        position += 8
        let end = position + length
        guard end <= bytes.count else {
            throw RenderError.invalidMidi("track \(trackIndex) exceeds file")
        }
        var cursor = position
        var runningStatus: UInt8?
        var channel: Int?
        var program = fallbackProgram
        var bankMSB = fallbackBank >> 7
        var bankLSB = fallbackBank & 0x7f
        var programChanges = 0
        var heardNote = false
        while cursor < end {
            _ = try readVariableLength(bytes, &cursor, end)
            guard cursor < end else {
                throw RenderError.invalidMidi("track \(trackIndex) ends after delta")
            }
            var status = bytes[cursor]
            if status & 0x80 != 0 {
                cursor += 1
                if status < 0xf0 {
                    runningStatus = status
                }
            } else {
                guard let value = runningStatus else {
                    throw RenderError.invalidMidi("track \(trackIndex) has no running status")
                }
                status = value
            }
            if status == 0xff {
                guard cursor < end else {
                    throw RenderError.invalidMidi("track \(trackIndex) has truncated meta event")
                }
                cursor += 1
                let size = try readVariableLength(bytes, &cursor, end)
                guard cursor + size <= end else {
                    throw RenderError.invalidMidi("track \(trackIndex) meta event exceeds track")
                }
                cursor += size
                continue
            }
            if status == 0xf0 || status == 0xf7 {
                let size = try readVariableLength(bytes, &cursor, end)
                guard cursor + size <= end else {
                    throw RenderError.invalidMidi("track \(trackIndex) SysEx exceeds track")
                }
                cursor += size
                continue
            }
            guard status < 0xf0 else {
                throw RenderError.invalidMidi(
                    "track \(trackIndex) contains system status 0x\(String(status, radix: 16))")
            }
            let kind = status >> 4
            let eventChannel = Int(status & 0x0f)
            if let current = channel, current != eventChannel {
                throw RenderError.invalidMidi(
                    "track \(trackIndex) mixes channels \(current) and \(eventChannel)")
            }
            channel = eventChannel
            let dataCount = kind == 0xc || kind == 0xd ? 1 : 2
            guard cursor + dataCount <= end else {
                throw RenderError.invalidMidi("track \(trackIndex) channel event is truncated")
            }
            let first = Int(bytes[cursor])
            let second = dataCount == 2 ? Int(bytes[cursor + 1]) : 0
            cursor += dataCount
            if kind == 0xb && first == 0 {
                bankMSB = second
            } else if kind == 0xb && first == 32 {
                bankLSB = second
            } else if kind == 0xc {
                if heardNote {
                    throw RenderError.invalidMidi(
                        "track \(trackIndex) changes program after notes begin")
                }
                program = first
                programChanges += 1
            } else if kind == 0x9 && second > 0 {
                heardNote = true
            }
        }
        guard heardNote else {
            throw RenderError.invalidMidi("track \(trackIndex) contains no notes")
        }
        guard programChanges <= 1 else {
            throw RenderError.invalidMidi(
                "track \(trackIndex) selects more than one initial program")
        }
        patches.append(MidiTrackPatch(
            program: program,
            bank: (bankMSB << 7) | bankLSB))
        position = end
    }
    return patches
}

func loadPatch(_ patch: MidiTrackPatch, from soundFont: URL, into sampler: AVAudioUnitSampler) throws {
    let bankMSB = patch.bank == 128
        ? UInt8(kAUSampler_DefaultPercussionBankMSB)
        : UInt8(kAUSampler_DefaultMelodicBankMSB)
    let bankLSB = patch.bank == 128 ? 0 : UInt8(patch.bank & 0x7f)
    try sampler.loadSoundBankInstrument(
        at: soundFont,
        program: UInt8(patch.program & 0x7f),
        bankMSB: bankMSB,
        bankLSB: bankLSB)
}

func render(
    midi: URL,
    soundFont: URL,
    output: URL,
    tailSeconds: Double,
    initialProgram: Int,
    initialBank: Int
) throws {
    let engine = AVAudioEngine()
    let format = AVAudioFormat(
        commonFormat: .pcmFormatFloat32,
        sampleRate: 44_100,
        channels: 2,
        interleaved: false)!
    let sequencer = AVAudioSequencer(audioEngine: engine)
    // LovePlusAudioSequence already emits one channel per SMF track. Asking
    // AVAudioSequencer to split channels creates an extra event-only track
    // for tempo/meta data and breaks the one-track/one-sampler mapping.
    try sequencer.load(from: midi, options: [])
    let patches = try readTrackPatches(
        midi: midi,
        fallbackProgram: initialProgram,
        fallbackBank: initialBank)
    let musicTracks = sequencer.tracks.filter { $0 !== sequencer.tempoTrack }
    guard patches.count == musicTracks.count else {
        throw RenderError.invalidMidi(
            "parsed \(patches.count) tracks but AVAudioSequencer exposed \(musicTracks.count) music tracks")
    }
    var samplers: [AVAudioUnitSampler] = []
    for (index, patch) in patches.enumerated() {
        let sampler = AVAudioUnitSampler()
        engine.attach(sampler)
        engine.connect(sampler, to: engine.mainMixerNode, format: format)
        do {
            try loadPatch(patch, from: soundFont, into: sampler)
        } catch {
            throw RenderError.invalidMidi(
                "track \(index) could not load patch \(patch.bank):\(patch.program): \(error)")
        }
        musicTracks[index].destinationAudioUnit = sampler
        samplers.append(sampler)
    }
    // Independent sampler outputs add at the mixer. Keep statistical headroom
    // for simultaneous tracks so the 16-bit render does not clip before the
    // runtime applies the original BCSAR archive volume.
    let mixGain = min(1.0, 1.0 / sqrt(Float(samplers.count)))
    engine.mainMixerNode.outputVolume = mixGain
    sequencer.prepareToPlay()
    let sequenceSeconds = sequencer.tracks.map(\.lengthInSeconds).max() ?? 0
    guard sequenceSeconds.isFinite && sequenceSeconds > 0 else {
        throw RenderError.invalidDuration(sequenceSeconds)
    }

    try engine.enableManualRenderingMode(
        .offline,
        format: format,
        maximumFrameCount: 4096)
    try engine.start()
    sequencer.currentPositionInSeconds = 0
    try sequencer.start()

    try FileManager.default.createDirectory(
        at: output.deletingLastPathComponent(),
        withIntermediateDirectories: true)
    let finalFileSettings: [String: Any] = [
        AVFormatIDKey: kAudioFormatLinearPCM,
        AVSampleRateKey: format.sampleRate,
        AVNumberOfChannelsKey: Int(format.channelCount),
        AVLinearPCMBitDepthKey: 16,
        AVLinearPCMIsFloatKey: false,
        AVLinearPCMIsBigEndianKey: false,
        AVLinearPCMIsNonInterleaved: false,
    ]
    let floatFileSettings: [String: Any] = [
        AVFormatIDKey: kAudioFormatLinearPCM,
        AVSampleRateKey: format.sampleRate,
        AVNumberOfChannelsKey: Int(format.channelCount),
        AVLinearPCMBitDepthKey: 32,
        AVLinearPCMIsFloatKey: true,
        AVLinearPCMIsBigEndianKey: false,
        AVLinearPCMIsNonInterleaved: false,
    ]
    let floatOutput = output.deletingLastPathComponent().appendingPathComponent(
        ".\(output.lastPathComponent).\(UUID().uuidString).float.wav")
    defer { try? FileManager.default.removeItem(at: floatOutput) }
    let buffer = AVAudioPCMBuffer(
        pcmFormat: engine.manualRenderingFormat,
        frameCapacity: engine.manualRenderingMaximumFrameCount)!
    let totalFrames = AVAudioFramePosition(
        ceil((sequenceSeconds + max(0, tailSeconds)) * format.sampleRate))

    var renderPeak: Float = 0
    do {
        let floatFile = try AVAudioFile(
            forWriting: floatOutput,
            settings: floatFileSettings,
            commonFormat: .pcmFormatFloat32,
            interleaved: false)
        while engine.manualRenderingSampleTime < totalFrames {
            let remaining = totalFrames - engine.manualRenderingSampleTime
            let requested = AVAudioFrameCount(min(
                AVAudioFramePosition(engine.manualRenderingMaximumFrameCount),
                remaining))
            let status = try engine.renderOffline(requested, to: buffer)
            switch status {
            case .success:
                if let channels = buffer.floatChannelData {
                    for channel in 0..<Int(buffer.format.channelCount) {
                        for frame in 0..<Int(buffer.frameLength) {
                            renderPeak = max(renderPeak, abs(channels[channel][frame]))
                        }
                    }
                }
                try floatFile.write(from: buffer)
            case .insufficientDataFromInputNode:
                continue
            case .cannotDoInCurrentContext:
                continue
            case .error:
                throw RenderError.renderStatus("AVAudioEngine returned .error")
            @unknown default:
                throw RenderError.renderStatus("unknown AVAudioEngine status")
            }
        }
    }

    sequencer.stop()
    engine.stop()
    // Keep every deterministic/random sequence below -3 dBFS before Vorbis
    // encoding.  The gain is measured once across the complete render and is
    // therefore identical for intro and loop slices.
    let targetPeak: Float = 0.7
    let postGain = renderPeak > targetPeak ? targetPeak / renderPeak : 1
    do {
        let floatFile = try AVAudioFile(forReading: floatOutput)
        let finalFile = try AVAudioFile(
            forWriting: output,
            settings: finalFileSettings,
            commonFormat: .pcmFormatFloat32,
            interleaved: false)
        let conversionBuffer = AVAudioPCMBuffer(
            pcmFormat: floatFile.processingFormat,
            frameCapacity: 4096)!
        while floatFile.framePosition < floatFile.length {
            try floatFile.read(into: conversionBuffer)
            if let channels = conversionBuffer.floatChannelData {
                for channel in 0..<Int(conversionBuffer.format.channelCount) {
                    for frame in 0..<Int(conversionBuffer.frameLength) {
                        channels[channel][frame] *= postGain
                    }
                }
            }
            try finalFile.write(from: conversionBuffer)
        }
    }
    let durationText = String(format: "%.3f", sequenceSeconds)
    let patchText = patches.map { "\($0.bank):\($0.program)" }.joined(separator: ",")
    let peakText = String(format: "%.8f", renderPeak)
    let postGainText = String(format: "%.8f", postGain)
    print(
        "OK\t\(output.path)\tsequence_seconds=\(durationText)" +
        "\trendered_frames=\(totalFrames)\tsample_rate=44100" +
        "\tsampler_count=\(samplers.count)\tmix_gain=\(mixGain)" +
        "\ttrack_patches=\(patchText)\trender_peak=\(peakText)" +
        "\tpost_gain=\(postGainText)\ttarget_peak=0.70000000")
}

do {
    guard (4...7).contains(CommandLine.arguments.count) else {
        throw RenderError.usage
    }
    let tail = CommandLine.arguments.count == 5
        ? Double(CommandLine.arguments[4]) ?? -1
        : 1.0
    guard tail >= 0 else { throw RenderError.usage }
    let initialProgram = CommandLine.arguments.count >= 6
        ? Int(CommandLine.arguments[5]) ?? -1
        : 0
    let initialBank = CommandLine.arguments.count == 7
        ? Int(CommandLine.arguments[6]) ?? -1
        : 0
    guard initialProgram >= 0 && initialBank >= 0 else { throw RenderError.usage }
    try render(
        midi: URL(fileURLWithPath: CommandLine.arguments[1]),
        soundFont: URL(fileURLWithPath: CommandLine.arguments[2]),
        output: URL(fileURLWithPath: CommandLine.arguments[3]),
        tailSeconds: tail,
        initialProgram: initialProgram,
        initialBank: initialBank)
} catch {
    FileHandle.standardError.write(Data("ERROR: \(error)\n".utf8))
    exit(1)
}
