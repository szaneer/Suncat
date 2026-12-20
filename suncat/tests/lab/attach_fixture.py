#!/usr/bin/env python3
"""@file
@brief Add a virtual test controller only in a disposable, network-isolated client source tree.
"""
from pathlib import Path
import re
import shutil


def prepare():
    """@brief Instrument the loopback-only test build. Never run while packaging a client."""
    root = Path.cwd().resolve()
    if (root != Path('/home/tester') or {p.name for p in Path('/sys/class/net').iterdir()} != {'lo'}
            or not Path('/.dockerenv').is_file()):
        raise SystemExit('The controller fixture requires the isolated test container.')
    target = root / 'qt/app/streaming'
    code = target / 'session.cpp'
    text = code.read_text()
    if 'controller_fixture' in text:
        raise SystemExit('Already instrumented. Restore the clean test source first.')
    for key, replacement in (
        ('#include "session.h"', '#include "session.h"\n#include "controller_fixture.hpp"\nstatic TestController suncatTest;'),
        ('    m_InputHandler = new SdlInputHandler(*m_Preferences, m_StreamConfig.width, m_StreamConfig.height);',
         '    m_InputHandler = new SdlInputHandler(*m_Preferences, m_StreamConfig.width, m_StreamConfig.height);\n'
         '    suncatTest.begin();'),
    ):
        if text.count(key) != 1:
            raise ValueError('Expected the test revision of Moonlight Qt')
        text = text.replace(key, replacement)
    text, cleaned = re.subn(r'^( +)delete m_InputHandler;', r'\1suncatTest.stop();\n\1delete m_InputHandler;', text, flags=re.M)
    if cleaned != 3:
        raise ValueError('Unexpected number of cleanup paths')
    shutil.copyfile(root / 'controller_fixture.hpp', target / 'controller_fixture.hpp')
    code.write_text(text)


if __name__ == '__main__':
    prepare()
