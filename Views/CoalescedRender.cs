namespace ZZMI.IconsEditor.Views;

// Runs a render pass off input events, coalescing bursts: after a burst, only the latest state is drawn.
internal sealed class CoalescedRender(Func<Task> pass, Action<Exception> onError)
{
    private Task running = Task.CompletedTask;
    private bool dirty;

    // A pass in flight checks this before showing its result, since the owner may be tearing down.
    internal bool Closed { get; private set; }

    internal void Request()
    {
        dirty = true;
        if (running.IsCompleted && !Closed)
            running = Run();
    }

    // Joins the loop so the owner can dispose what a pass still reads.
    internal async Task CompleteAsync()
    {
        Closed = true;
        await running;
    }

    private async Task Run()
    {
        try
        {
            while (dirty && !Closed)
            {
                dirty = false;
                await pass();
            }
        }
        catch (Exception ex)
        {
            onError(ex);
        }
    }
}
