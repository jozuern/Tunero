# Change a service's start type

## Summary
Changes when this service starts: automatically with Windows, a little later, on demand (Manual) or never (Disabled). Only Disabled also stops it right away.

## How it works
The start type is changed through the Service Control Manager [1], the same as in the Services console. Automatic starts the service with Windows. Automatic (delayed) starts it after the others; Windows does not allow that for services of a group with a fixed starting order [2]. On Manual, a program starts it, another service that needs it, or Windows itself on an event such as a new device [3]. A disabled service cannot be started at all [1].

Whether the service starts with Windows changes from the next restart on. Disabled counts at once: Tunero also stops the service now. If another running service needs it, it keeps running until the restart.

Some services exist once per account: Windows makes them from a template at sign-in [4]. Tunero changes the template, so the change applies to every account from its next sign-in on.

Undo restores the start type, the delayed start and whether the service was running.

## Why it can help
Services that start with Windows use memory and can do work in the background. On demand, they only run when something needs them.

## Evidence
Most services use almost no processor time while idle, so the frame rate effect is usually not measurable.

## Trade-offs & risks
What needs a disabled service stops working with it: programs, features of Windows and other services. The confirmation names those services. Manual is the safer choice.

Of Windows' own services, the ones Tunero explains can go to Manual. Everything else about Windows' own services needs "Allow risky changes" in Settings. Tunero never changes the services that signing in, the network, the protection of the PC, updates or drives need, nor what those need to start. Windows itself also refuses changes to some services [5]. Microsoft lists which services should stay on in its guide for Windows IoT Enterprise [6].

## When not to use it
For services you do not know. If you are not sure, choose Manual instead of Disabled.

## Sources
1. https://learn.microsoft.com/en-us/windows/win32/api/winsvc/nf-winsvc-changeserviceconfigw
2. https://learn.microsoft.com/en-us/windows/win32/api/winsvc/ns-winsvc-service_delayed_auto_start_info
3. https://learn.microsoft.com/en-us/windows/win32/services/service-trigger-events
4. https://learn.microsoft.com/en-us/windows/application-management/per-user-services-in-windows
5. https://learn.microsoft.com/en-us/windows/win32/api/winsvc/ns-winsvc-service_launch_protected_info
6. https://learn.microsoft.com/en-us/windows/iot/iot-enterprise/optimize/services
