/*
Copyright (c) PlumTool Dev Team. All rights reserved.
Licensed under the MIT License.
*/

namespace PlumTool.Contracts.Services;

public interface IActivationService
{
    Task ActivateAsync(object activationArgs);
}