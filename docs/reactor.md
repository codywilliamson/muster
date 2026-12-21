# Reactor investigation notes

## Explicit exit and the last tray icon

The [AppClosed description](https://github.com/microsoft/microsoft-ui-reactor/blob/16062a1283235769fd5c39b0cbb45b1413ec9fe8/src/Reactor/Hosting/WindowEnums.cs#L156-L168) mentions both closing a window and exiting the app. The [explicit exit implementation](https://github.com/microsoft/microsoft-ui-reactor/blob/16062a1283235769fd5c39b0cbb45b1413ec9fe8/src/Reactor/Hosting/ReactorApp.cs#L910-L918) prepares the windows and exits the message loop. A [teardown comment](https://github.com/microsoft/microsoft-ui-reactor/blob/16062a1283235769fd5c39b0cbb45b1413ec9fe8/src/Reactor/Hosting/ReactorApp.cs#L1158-L1165) says this path bypasses normal window closing.

An upstream test could clarify which callbacks an app can depend on. Run each case in a separate process under `ShutdownPolicy.Explicit`, with one window and one tray icon. Record window closing reasons and tray closure before the process exits.

1. Close the window through its caption and cancel the close. Verify the tray can restore it.
2. Call `window.Close()` and record the reason. Close the tray and exit.
3. Call `ReactorApp.Exit()` directly with both surfaces open. Compare delivered events with the explicit close case.

Muster uses the first path for close-to-tray and explicitly releases its tray icon on Quit. The direct-exit case still needs an isolated repro. The source difference alone doesn't establish a leaked icon. Clarifying the API docs and adding lifecycle coverage would be useful even if the behavior is intentional.
