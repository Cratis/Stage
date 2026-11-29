// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Stage.Contracts.Execution;

internal sealed record BodyCompilerDiagnostic((string Path, int Line)? Location, string Description, string Id, string Message);
