# Third-Party Notice — rdp-dvc-plugin-samples

This project incorporates code from
[microsoft/rdp-dvc-plugin-samples](https://github.com/microsoft/rdp-dvc-plugin-samples),
used as the DVC transport layer foundation.

The `rdp-dvc-plugin-samples/` directory is a vendored copy of upstream commit
`d71d3689f2b63d2ea052b765d6ac792ec6dbbc9e`. Only `Simple/dotnet` differs from upstream:
`rdp-simple-plugin-client` (`Program.cs`, `RdpPlugin.cs`, the `.csproj`, and the added
`PipeFraming.cs`) and `rdp-simple-plugin-server` (`SimpleServer.cs`, `.csproj`). Every other
file is unmodified.

---

MIT License

Copyright (c) Microsoft Corporation.

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
