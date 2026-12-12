#!/usr/bin/env python3
"""Run the checks of swing detection and of the production contact runtime and vessel queue in host fixtures."""
import sys

from validate import (DEFAULT_SOURCE, MANUAL_RUNTIME_PROGRAM, MANUAL_RUNTIME_SOURCES, SWING_PROGRAM, SWING_SOURCES,
                      _run_managed_project)


if __name__ == '__main__':
    result = 0
    for name, sources, program in (('SwingDetectionChecks', SWING_SOURCES, SWING_PROGRAM),
                                   ('ManualContactRuntimeChecks', MANUAL_RUNTIME_SOURCES, MANUAL_RUNTIME_PROGRAM)):
        code, output = _run_managed_project(DEFAULT_SOURCE, name, [DEFAULT_SOURCE / path for path in sources], program)
        print(output)
        result = result or code
    sys.exit(result)
