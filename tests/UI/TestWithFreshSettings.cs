namespace UITests;

// xUnit creates a new instance for each test. Restore settings after the fixture's
// window close handlers, which may themselves save preferences or search history.
public abstract class TestWithFreshSettings : IDisposable
{
    private readonly FreshSettings _settings = new();

    protected virtual void CleanUp()
    {
    }

    public void Dispose()
    {
        try
        {
            CleanUp();
        }
        finally
        {
            _settings.Dispose();
        }
    }
}
