# the tables of src/Fleetwright.Numerics/Maths.Tables.cs, from 60 digits
from decimal import Decimal as D, getcontext
from fractions import Fraction as F
getcontext().prec=70
def ln(x): return D(x).ln()
def fl(d): return float(d)            # nearest double (Decimal -> float rounds right)
def lit(v): return repr(v)
def atan(q):                           # q a Decimal in 0..1
    n=0
    while q>D('0.01'): q=q/(1+(1+q*q).sqrt()); n+=1
    s=t=q; k=1; z=q*q
    while abs(t)>D(10)**-66: t=-t*z; k+=2; s+=t/k
    return s*2**n
LN2=ln(2); PI=4*atan(D(1))
out=[]
def table(name,doc,vals,per):
    out.append(f"    /// <summary>{doc}</summary>\n    static readonly double[] {name} =\n    [")
    for i in range(0,len(vals),per): out.append("        "+", ".join(lit(v) for v in vals[i:i+per])+",")
    out.append("    ];\n")
v=[]
for j in range(32):
    t=(LN2*j/32).exp(); h=fl(t); v+=[h,fl((t-D(h))/D(h))]
table("ExpOf","2^(j/32), and what its double leaves out, as a share of it.",v,4)
v=[]
# z in [0.6875, 1.375): the 1/128 it falls in; 1/z there to 7 bits, so z times it less 1 is all but exact
for i in range(88,177):
    c=F(i,128); inv=F(round(128/c),128)
    if i==128: inv=F(1)
    l=-ln(D(inv.numerator)/D(inv.denominator)); h=D(round(l*2**42))/2**42
    v+=[float(inv),fl(h),fl(l-h)]
table("LogOf","For the 128th of 1 a number is nearest to, 88 to 176: about one over it, that one's -log to 42 places, and the rest.",v,3)
v=[]
for i in range(17):
    a=atan(D(i)/16); h=fl(a); v+=[h,fl(a-D(h))]
table("AtanOf","The arctangent of i/16, and what its double leaves out.",v,4)
def two(name,x,bits=None):
    if bits is None: h=fl(x)
    else:
        import math; e=math.frexp(float(x))[1]; q=bits-e; h=float(D(int(x*2**q))/D(2)**q) if q<900 else 0
    out.append(f"    const double {name}Hi = {lit(h)}, {name}Lo = {lit(fl(x-D(h)))};")
two("Ln2",LN2,42); two("Ln2Of32",LN2/32); two("LogTen",1/ln(10)); two("LogTwo",1/LN2)
two("Pi",PI); two("HalfPi",PI/2)
out.append(f"    const double Per32Ln2 = {lit(fl(32/LN2))};")
open("src/Fleetwright.Numerics/Maths.Tables.cs","w",encoding="utf-8",newline="\n").write("namespace Fleetwright.Numerics;\n\n// Made by tools/maths_tables.py from 70 digits: don't edit.\npublic static partial class Maths\n{\n"+"\n".join(out)+"\n}\n")
