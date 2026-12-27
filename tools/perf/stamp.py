"""Copies stdin to stdout with the seconds since <start, unix time> before every line."""
import sys, time
t0 = float(sys.argv[1])
for line in sys.stdin.buffer:
    sys.stdout.buffer.write(b"%8.2f " % (time.time() - t0) + line)
    sys.stdout.buffer.flush()
