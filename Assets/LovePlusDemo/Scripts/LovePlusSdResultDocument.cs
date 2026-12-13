using System;
using System.IO;
using System.Linq;
using UnityEngine;

namespace LovePlus.Demo
{
    [Serializable]
    public sealed class LovePlusSdResultDocument
    {
        public string schema;
        public float framesPerSecond;
        public float heartStartMilliseconds;
        public float meterStartMilliseconds;
        public float finishMilliseconds;
        public float maxDeltaMilliseconds;
        public float blinkMinimumMilliseconds;
        public float blinkRandomMilliseconds;
        public LovePlusSdResultSelection[] results;
        public LovePlusSdResultModel[] models;

        public static LovePlusSdResultDocument FromJson(string json)
        {
            var value = JsonUtility.FromJson<LovePlusSdResultDocument>(json);
            if (value == null || value.schema != "loveplus-sd-result-contract-v1" ||
                value.framesPerSecond <= 0 || value.results == null || value.results.Length != 15 ||
                value.models == null || value.models.Length != 6)
            {
                throw new InvalidDataException("Missing or invalid original SD result contract. Rebuild native content.");
            }
            for (var heroine = 0; heroine < 3; heroine++)
            {
                for (var grade = 0; grade < 5; grade++)
                {
                    var row = value.Select(heroine, grade);
                    if (string.IsNullOrEmpty(row.motion) || row.faces == null || row.faces.Length == 0 ||
                        row.sounds == null || row.evaluationSound == 0 || row.durationFrames <= 0 || row.loop ||
                        row.evaluationFrames == null || row.evaluationFrames.Length == 0 ||
                        row.evaluationPositionUnits != "metres" ||
                        row.evaluationFrames.Any(frame => frame.position == null || frame.position.Length != 3))
                    {
                        throw new InvalidDataException("Incomplete original SD result selection.");
                    }
                }
            }
            return value;
        }

        public LovePlusSdResultSelection Select(int heroine, int grade)
        {
            var matches = results.Where(row => row.heroine == heroine && row.grade == grade).ToArray();
            if (matches.Length != 1)
            {
                throw new InvalidDataException($"No unique original SD result for heroine={heroine}, grade={grade}.");
            }
            return matches[0];
        }

        public LovePlusSdResultModel SelectModel(int heroine, int month)
        {
            var matches = models.Where(row => row.heroine == heroine && row.months.Contains(month)).ToArray();
            if (matches.Length != 1) throw new InvalidDataException("No unique native SD model for the game date.");
            return matches[0];
        }
    }

    [Serializable]
    public sealed class LovePlusSdResultModel
    {
        public int heroine;
        public int selector;
        public int[] months;
        public string model;
    }

    [Serializable]
    public sealed class LovePlusSdResultSelection
    {
        public int heroine;
        public int grade;
        public int state;
        public string motion;
        public float durationFrames;
        public bool loop;
        public LovePlusSdFaceKey[] faces;
        public LovePlusSdSoundKey[] sounds;
        public string evaluationSource;
        public string evaluationTexture;
        public float evaluationSoundFrame;
        public uint evaluationSound;
        public LovePlusSdEvaluationFrame[] evaluationFrames;
        public string evaluationPositionUnits;
    }

    [Serializable]
    public sealed class LovePlusSdEvaluationFrame
    {
        public float[] position;
        public float scale;
    }

    [Serializable]
    public sealed class LovePlusSdFaceKey
    {
        public float frame;
        public string baseTexture;
        public string openTexture;
        public string closedTexture;
    }

    [Serializable]
    public sealed class LovePlusSdSoundKey
    {
        public float frame;
        public uint selector;
    }
}
