# Digital Center hook probe

This helper records exactly what Digital Center sends to its playback-start command. It does not play audio, open a window, or send lighting data.

Configure Digital Center's playback-start command as:

```text
"D:\git\LED Lighting\publish\tools\DigitalCenterHookProbe.exe" "{center}" "{artist}" "{title}" "{path}" "{coverurl}"
```

Start a karaoke track, then inspect:

```text
D:\git\LED Lighting\publish\tools\hook-probe-logs\latest.txt
```

The same folder retains a timestamped JSON record for every invocation. Restore the normal lighting-controller command after the test.
