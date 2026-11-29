using System;

namespace AiMeter.Models;

/// <summary>
/// Marks an <see cref="AppConfig"/> property as runtime state rather than a user setting.
/// The settings edit session snapshots/restores only the properties without this attribute.
/// </summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class RuntimeStateAttribute : Attribute
{
}
