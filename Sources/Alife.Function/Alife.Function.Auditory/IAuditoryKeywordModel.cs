using System.Collections.Generic;

namespace Alife.Function.Auditory;

public interface IAuditoryKeywordModel
{
    IAudioRecognizer CreateKeywordRecognizer(IReadOnlyList<string> keywords);
    void DestroyKeywordRecognizer(IAudioRecognizer keywordRecognizer);
}
