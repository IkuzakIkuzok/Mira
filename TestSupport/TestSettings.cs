global using Mira.Testing;
global using Xunit;

// The existing regressions use process-wide culture, allocation measurements and UI state.
// Keep execution sequential while exposing each case independently to the runner.
[assembly: CollectionBehavior(DisableTestParallelization = true)]
[assembly: CaptureConsole]
