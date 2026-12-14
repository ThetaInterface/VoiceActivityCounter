using System;

namespace VAC.Exceptions;

public sealed class NotInitializedException(string message) : Exception(message);