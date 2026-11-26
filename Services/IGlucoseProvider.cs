using GlucoseTaskbarWidget.Models;

namespace GlucoseTaskbarWidget.Services;

public interface IGlucoseProvider
{
    Task<IReadOnlyList<GlucoseReading>> GetReadingsAsync(int count, CancellationToken cancellationToken);
}
