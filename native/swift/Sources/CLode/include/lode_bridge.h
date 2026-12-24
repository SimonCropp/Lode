/*
 * Brings the ABI structs into Swift without their prototypes: this library provides those symbols
 * itself, with @_cdecl, so importing declarations for them as well would only invite a clash.
 *
 * The canonical header is reached by a relative include rather than copied, because two copies of
 * a struct layout is exactly the bug LODE_VERSION exists to catch.
 */
#ifndef LODE_BRIDGE_H
#define LODE_BRIDGE_H

#define LODE_TYPES_ONLY
#include "../../../../include/lode.h"

#endif
