#include <stdint.h>
#include <stdlib.h>
#include <stddef.h>
#include <string.h>
#include <unistd.h>
typedef uint32_t U;
typedef uint16_t W;
static U seq=1, fmt, policy, busy, delay, denylisten, registered=500;
static U transient, advance, latePrivate;
static void *payload, *owner, *opener;
static size_t prefix[2] = {4,0};
void *GlobalAlloc(U flags, size_t size) { size_t *raw=calloc(1,sizeof(size_t)+size); raw[0]=size; return raw+1; }
void *GlobalFree(void *p) { if(p)free((size_t *)p-1); return NULL; }
size_t GlobalSize(void *p) {return ((size_t*)p)[-1];}
void *GlobalLock(void *p) {return p;}
int GlobalUnlock(void *p) {return 1;}
U RegisterClipboardFormatW(W *name) {return ++registered;}
U GetClipboardSequenceNumber() {return seq;}
int AddClipboardFormatListener(void *h) {return !denylisten;}
int RemoveClipboardFormatListener(void *h) {return 1;}
void *GetClipboardOwner() {return owner;}
int OpenClipboard(void *h) {if (busy) {--busy;return 0;} opener=h; return 1;}
int CloseClipboard(){opener=NULL;return 1;}
int EmptyClipboard() {owner=opener; GlobalFree(payload); payload=NULL;fmt=0;policy=0;seq++;return 1;}
void *SetClipboardData(U format,void *h) {fmt=format; payload=h; ++seq;return h;}
int IsClipboardFormatAvailable(U f) {return f==fmt || f==policy;}
void *GetClipboardData(U f) {
 if (f==policy) return &prefix[1]; 
 if (f!=fmt) return NULL;
 if (transient) { --transient; return NULL; }
 if (delay)usleep(delay*1000);
 if (advance) { ++seq; advance=0; }
 if (latePrivate) { policy=501; latePrivate=0; }
 return payload;
}
U DragQueryFileW(void *h,U i,W *path,U len){
 unsigned char *p=h;
 if (*(U*)p!=20 || *(U*)(p+16)!=1) return 0;
 W *start=(W*)(p+20); U n=0;
 while(*start) {
  U k=0;while(start[k])k++;
  if(i==n) {if (path && len>k) memcpy(path,start,(k+1)*2); return k;}
  ++n; start+=k+1;
 }
 return i==0xffffffff?n:0;
}
void SetMockText(W *s, U pol,U value,U attempts,U ms) {
 EmptyClipboard();
 U n=0;while(s[n])n++;
 W *data=GlobalAlloc(0,2*n+2);
 memcpy(data,s,2*n);
 SetClipboardData(13,data);
 prefix[1]=value; policy=pol;busy=attempts;delay=ms;
 transient=advance=latePrivate=0;
}
void RenderBehavior(U nulls,U seqChange,U secret) {transient=nulls;advance=seqChange;latePrivate=secret;}
void Externalize(){owner=NULL;seq++;}
void ForceFallback(){denylisten=1;}
