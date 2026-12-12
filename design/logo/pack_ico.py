import struct, sys, pathlib
sizes=[16,20,24,32,48,64,256]
data=[pathlib.Path(f"ico/{s}.png").read_bytes() for s in sizes]
out=struct.pack("<HHH",0,1,len(sizes)); off=6+16*len(sizes); body=b""
for s,d in zip(sizes,data):
    out+=struct.pack("<BBBBHHII",s%256,s%256,0,0,1,32,len(d),off); off+=len(d); body+=d
pathlib.Path("raad.ico").write_bytes(out+body); print("ok", len(out+body))
