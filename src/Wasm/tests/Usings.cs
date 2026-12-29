global using Xunit;

global using JetBrains.Annotations;

global using Microsoft.Extensions.Logging;
global using Microsoft.Extensions.Logging.Abstractions;

using Xunit.Sdk;
using Xunit.v3;

#if DISABLEPARALLELIZATION
[assembly: Parallelization(Mode = ParallelMode.None)]
#else
[assembly: Parallelization(Mode = ParallelMode.All)]
#endif