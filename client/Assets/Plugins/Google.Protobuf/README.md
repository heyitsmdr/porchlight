# Google.Protobuf

The Protobuf runtime for C#, used to read and write messages generated from `proto/`.

- Version: 3.36.2, matching `protoc` 36.2 (the version used by `tools/gen-proto.ps1`).
- Source: the `Google.Protobuf` package on nuget.org, file `lib/netstandard2.0/Google.Protobuf.dll`.
- License: BSD 3-Clause, https://github.com/protocolbuffers/protobuf/blob/main/LICENSE

Its `System.Memory` and `System.Runtime.CompilerServices.Unsafe` dependencies are part of Unity's .NET Standard 2.1 profile, so they are not copied here.

When upgrading `protoc`, upgrade this DLL to the matching `3.x` version and regenerate.
