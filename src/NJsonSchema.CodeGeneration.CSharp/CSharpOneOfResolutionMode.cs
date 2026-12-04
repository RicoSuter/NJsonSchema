//-----------------------------------------------------------------------
// <copyright file="CSharpOneOfResolutionMode.cs" company="NJsonSchema">
//     Copyright (c) Rico Suter. All rights reserved.
// </copyright>
// SPDX-License-Identifier: MIT
//-----------------------------------------------------------------------

namespace NJsonSchema.CodeGeneration.CSharp
{
    /// <summary>Controls how a C# type is selected for oneOf and discriminated anyOf schemas.</summary>
    public enum CSharpOneOfResolutionMode
    {
        /// <summary>Use the existing C# type resolution behavior.</summary>
        Legacy,

        /// <summary>Preserve supported discriminator unions and report unsupported schemas.</summary>
        Polymorphic
    }
}
