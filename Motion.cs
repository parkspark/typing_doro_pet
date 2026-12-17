using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

// Estimate local motion around each midpoint on an 8-pixel grid.
// Both endpoints are sampled symmetrically, including on reverse playback.
sealed class Motion : IDisposable {
    const int N=320, Grid=41;
    readonly Rectangle rect=new Rectangle(0,0,N,N);
    readonly Bitmap decoded=new Bitmap(N,N,PixelFormat.Format32bppPArgb);
    public readonly Bitmap Output=new Bitmap(N,N,PixelFormat.Format32bppPArgb);
    int[] a=new int[N*N], b=new int[N*N], pixels=new int[N*N];
    int[] lumaA=new int[N*N], lumaB=new int[N*N];
    readonly int[] dx=new int[Grid*Grid], dy=new int[Grid*Grid];
    readonly int[] temp=new int[Grid*Grid];
    public void Push(Image gif,int index) {
        gif.SelectActiveFrame(FrameDimension.Time,index);
        var swap=a; a=b; b=swap;
        swap=lumaA; lumaA=lumaB; lumaB=swap;
        using(var g=Graphics.FromImage(decoded)) {
            g.CompositingMode=System.Drawing.Drawing2D.CompositingMode.SourceCopy;
            g.DrawImageUnscaled(gif,0,0);
        }
        var data=decoded.LockBits(rect,ImageLockMode.ReadOnly,decoded.PixelFormat);
        try { Marshal.Copy(data.Scan0,b,0,b.Length); } finally { decoded.UnlockBits(data); }
        for(int i=0;i<b.Length;i++) {
            int c=b[i];
            lumaB[i]=c==0 ? -40 : (((c>>16)&255)+2*((c>>8)&255)+(c&255))>>2;
        }
    }
    static int Clamp(int x,int low,int high) { return x<low?low:x>high?high:x; }
    int Cost(int center,int x,int y) {
        int off=x+N*y, sum=(x*x+y*y)*2;
        for(int row=-6;row<=6;row+=3) {
            int p=center+row*N;
            for(int col=-6;col<=6;col+=3)
                sum+=Math.Abs(lumaA[p+col-off]-lumaB[p+col+off]);
        }
        return sum;
    }
    void Smooth(int[] field) {
        for(int i=0;i<field.Length;i++) {
            int x=i%Grid;
            temp[i]=field[x==0?i:i-1]+2*field[i]+field[x==Grid-1?i:i+1];
        }
        for(int i=0;i<field.Length;i++)
            field[i]=temp[i<Grid?i:i-Grid]+2*temp[i]+temp[i>=field.Length-Grid?i:i+Grid];
    }
    public void Estimate() {
        for(int i=0;i<dx.Length;i++) {
            int center=Clamp(i%Grid*8,16,N-17)+N*Clamp(i/Grid*8,16,N-17);
            int u=0,v=0,best=Cost(center,0,0);
            if(best>55) {
                for(int step=4;step>0;step/=2) {
                    int ox=u,oy=v;
                    for(int y=oy-step;y<=oy+step;y+=step)
                    for(int x=ox-step;x<=ox+step;x+=step) {
                        int cost=Cost(center,x,y);
                        if(cost<best) {best=cost;u=x;v=y;}
                    }
                }
            }
            dx[i]=u; dy[i]=v;
        }
        Smooth(dx); Smooth(dy);
    }
    // Packed premultiplied channels, with 8 fractional bits per weight.
    static int Mix(int a,int b,int t) {
        unchecked {
            const int mask=0xff00ff;
            int rb=(((a&mask)*(256-t)+(b&mask)*t)>>8)&mask;
            int ag=((((a>>8)&mask)*(256-t)+((b>>8)&mask)*t)&(mask<<8));
            return rb|ag;
        }
    }
    static int Sample(int[] src,int x,int y) {
        x=Clamp(x,0,(N-1)*256-1); y=Clamp(y,0,(N-1)*256-1);
        int p=(y>>8)*N+(x>>8), t=x&255;
        return Mix(Mix(src[p],src[p+1],t),Mix(src[p+N],src[p+N+1],t),y&255);
    }
    static int Vector(int[] field,int i,int x,int y) {
        return ((field[i]*(8-x)+field[i+1]*x)*(8-y)
              +(field[i+Grid]*(8-x)+field[i+Grid+1]*x)*y)>>1;
    }
    public void Render(double fraction) {
        int t=Clamp((int)(fraction*256+0.5),0,256);
        for(int y=0,p=0;y<N;y++)
        for(int x=0;x<N;x++,p++) {
            int i=(y>>3)*Grid+(x>>3);
            int u=Vector(dx,i,x&7,y&7),v=Vector(dy,i,x&7,y&7);
            int c;
            if((u|v)==0) c=Mix(a[p],b[p],t);
            else {
                int sx=x*256-(u*t>>8),sy=y*256-(v*t>>8);
                c=Mix(Sample(a,sx,sy),Sample(b,sx+u,sy+v),t);
            }
            // The host window uses a color key, so make its outline binary.
            if(c>=0) c=0;
            else if((c>>24)!=-1) {
                int alpha=(int)((uint)c>>24);
                c=unchecked((int)0xff000000) | ((((c>>16)&255)*255/alpha)<<16)
                    | ((((c>>8)&255)*255/alpha)<<8) | ((c&255)*255/alpha);
            }
            pixels[p]=c;
        }
        var data=Output.LockBits(rect,ImageLockMode.WriteOnly,Output.PixelFormat);
        try { Marshal.Copy(pixels,0,data.Scan0,pixels.Length); } finally { Output.UnlockBits(data); }
    }
    public void Dispose() { decoded.Dispose(); Output.Dispose(); }
}
