#!/bin/sh
# Builds linux-x64/srs_miniaudio.so. PulseAudio (also the one of PipeWire) and ALSA are loaded when it runs, so their
# headers aren't needed.
set -e
cd "$(dirname "$0")"
mkdir -p linux-x64
cc -O2 -Wall -Wno-unused-function -shared -fPIC -fvisibility=hidden srs_miniaudio.c -o linux-x64/srs_miniaudio.so \
   -ldl -lpthread -lm
