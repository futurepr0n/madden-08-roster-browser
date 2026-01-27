import sys

with open(sys.argv[1], 'rb') as f:
    data = f.read(128)
    print(data.hex())
