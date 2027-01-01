namespace Schulmessenger.Tests.Common;

/// <summary>
/// Deaktiviert parallele Testausführung für Tests, die gemeinsam Umgebungsvariablen verändern.
/// </summary>
[CollectionDefinition("EnvironmentVariables", DisableParallelization = true)]
public class EnvVarsCollection;