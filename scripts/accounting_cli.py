#!/usr/bin/env python3
"""Invoke a locally installed Core. No network or database; JSON stdin/stdout."""
import argparse
import os
import subprocess
import sys

parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument("--core-bin", default=os.environ.get("ACCOUNTING_CORE_BIN"))
args = parser.parse_args()
if not args.core_bin:
    parser.error("--core-bin or ACCOUNTING_CORE_BIN is required")
try:
    result = subprocess.run([args.core_bin], input=sys.stdin.buffer.read(), capture_output=True, timeout=30)
except (OSError, subprocess.TimeoutExpired) as error:
    sys.exit(str(error))
sys.stdout.buffer.write(result.stdout)
sys.stderr.buffer.write(result.stderr)
sys.exit(result.returncode)
