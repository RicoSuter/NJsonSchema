//-----------------------------------------------------------------------
// <copyright file="CSharpOneOfResolutionMode.cs" company="NJsonSchema">
//     Copyright (c) Rico Suter. All rights reserved.
// </copyright>
// SPDX-License-Identifier: MIT
//-----------------------------------------------------------------------

namespace NJsonSchema.CodeGeneration.CSharp
{
    /// <summary>Controls how a C# type is selected for a oneOf schema.</summary>
    public enum CSharpOneOfResolutionMode
    {
        /// <summary>Use the first alternative that does not accept null.</summary>
        Legacy,

        /// <summary>Preserve supported discriminator unions and report unsupported schemas.</summary>
        Polymorphic
    }
}
