# Allowed suppressions

Each line of `allowed-suppressions.txt` is `path|id`: a suppression the policy tests accept, reviewed here.

- `Directory.Build.targets|WarningsNotAsErrors`: IL3000 and IL3002, only in a Native AOT publish, stay warnings rather
  than errors. Six of them come from Silk.NET's native library loader (`DefaultPathResolver` reading an assembly's
  location and the dependency context), which finds the libraries beside the executable anyway. They can't be fixed
  here, and CI's AOT step fails unless the warnings are exactly those six, so a new one from this code still fails.
