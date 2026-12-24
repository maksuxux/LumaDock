#include <stdint.h>
#include <string.h>
#include <stdlib.h>
#include <stdio.h>
#include <stdatomic.h>

typedef void *P;
typedef int H;
typedef struct { P *slots; } Object;
#define OBJ(NAME, ...) static P NAME##_v[] = { query, add, release, __VA_ARGS__ }; static Object NAME = { NAME##_v };
#define MAKE(NAME, EXPR) static H NAME(Object *obj, P *result) { (void)obj; *result = (EXPR); if (*result) add(*result); return 0; }
#define NUM(NAME, TYPE, EXPR) static H NAME(Object *obj, TYPE *result) { (void)obj; *result = (EXPR); return 0; }

static atomic_int refs, stopped, has, vol=42, muted, version, mode, clicks, opened, poll, noaudio;
static atomic_llong tick=600000000;
static atomic_int player, seeks, duration=120;
void SetPlayer(int n){player=n;}
void SetDuration(int n){duration=n;}
int Seeks(){return seeks;}
int RefCount(){return refs;}
int Clicks(){return clicks;}
int Opens(){return opened;}
int Polls(){return poll;}
int Playing(){return !stopped;}
int Ver(){return version;}
int Vol(){return vol;}
int Muted(){return muted;}
void Fail(int v){mode=v;}
void Enable(int v){has=v;}
void AudioFail(int v){noaudio=v;}
void SetTitle(int v){version=v;}
void keybd_event(uint8_t key, uint8_t scan, unsigned flags, uintptr_t extra){
    if (flags != 3) return;
    if (key==0xB0) version++;
    if (key==0xB1) version--;
    if (key==0xB3) stopped=!stopped;
    if (key==0xAF) vol+=2;
    if (key==0xAE) vol-=2;
    if (key==0xAD) muted=!muted;
    clicks++;
}

int RoInitialize(unsigned init) { return 0; }
void RoUninitialize(){ }
static int add(Object *o){if(o) ++refs; return 2;}
static int release(Object*o){if(o)--refs; return 1;}
static H query(Object *self, unsigned *id, P *res);
NUM(status, int, 1)
OBJ(info,0,0,0,0,status)
NUM(length, int64_t, 16)
OBJ(randomObj,0,0,0,length)
static H query(Object *self, unsigned *id, P *res){
    if(id[0]==0x36) *res=&info;
    else if(id[0]==0x905a0fe1) *res=&randomObj;
    else *res=self;
    add(*res);
    return 0;
}
static H readStream(P self, uint8_t *bytes, int len, int *actual){
    *actual = len;
    for(int i=0;i<len;i++) bytes[i]=(uint8_t)(i+version);
    return 0;
}
OBJ(streamObj,readStream)
int CreateStreamOverRandomAccessStream(P s, P id, P *res) { *res=&streamObj; add(*res); opened++; return 0;}
MAKE(getStream,&randomObj)
OBJ(streamOp,0,0,0,0,0,getStream)
MAKE(openAsync,&streamOp)
OBJ(reference,0,0,0,openAsync)
MAKE(getThumb,&reference)
H WindowsCreateString(uint16_t *text, int len, P *out){
    *out = calloc(len+1, 2);
    memcpy(*out,text,2*len);
    return 0;
}
H WindowsDeleteString(P h){free(h); return 0;}
P WindowsGetStringRawBuffer(uint16_t *str, unsigned *len){*len=0; while(str[*len])(*len)++; return str;}
static H title(P self,P *res){uint16_t val[]={'H','i',' ',(uint16_t)('0'+version),0}; return WindowsCreateString(val,4,res);}
static H sourceApp(P self,P *res){uint16_t val[]={'A','p','p',(uint16_t)('0'+player),0}; return WindowsCreateString(val,4,res);}
static H artist(P self,P *res){uint16_t val[]={'M','e',0}; return WindowsCreateString(val,2,res);}
OBJ(properties,0,0,0,title,0,artist,artist,0,0,0,0,0,getThumb)
MAKE(getMetadata,&properties)
OBJ(metadataOp,0,0,0,0,0,getMetadata)
MAKE(getMetadataAsync,&metadataOp)
NUM(start,int64_t,0) NUM(end,int64_t,duration*10000000LL) NUM(position,int64_t,tick)
OBJ(timeline,0,0,0,start,end,start,end,position,start)
MAKE(getTimeline,&timeline)
NUM(canSeek,uint8_t,1)
OBJ(controls,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,canSeek)
MAKE(getControls,&controls)
NUM(state,int,stopped?5:4)
NUM(rate,double,1.0)
OBJ(speed,0,0,0,rate)
MAKE(getRate,&speed)
OBJ(playback,0,0,0,getControls,state,0,0,getRate)
MAKE(getPlayback,&playback)
NUM(ok,uint8_t,!mode)
OBJ(buttonOp,0,0,0,0,0,ok)
static H next(P self,P *out){if(mode==2)return -1; if(!mode)version++; *out=&buttonOp; add(*out); return 0;}
static H previous(P self,P *out){if(!mode)version--; *out=&buttonOp; add(*out); return 0;}
static H toggle(P self, P *out){if(!mode)stopped=!stopped; *out=&buttonOp; add(*out); return 0;}
static H seek(P self,int64_t time,P *out){seeks++;tick=time;*out=&buttonOp; add(*out);return 0;}
OBJ(session,0,0,0,sourceApp,getMetadataAsync,getTimeline,getPlayback,0,0,0,0,0,0,next,previous,0,0,toggle,0,0,0,seek)
MAKE(getCurrent,has?&session:NULL)
OBJ(manager,0,0,0,getCurrent)
MAKE(getManager,&manager)
OBJ(managerOp,0,0,0,0,0,getManager)
MAKE(request,&managerOp)
OBJ(factory,0,0,0,request)
int RoGetActivationFactory(P h, unsigned *id,P *res){ if(id[0]!=0x2050c4ee) return -1; *res=&factory; add(*res); return 0;}
NUM(getMute,int,muted)
NUM(getVolume,float,vol/100.0)
static H setVolume(P self,float scalar,P context){vol=(int)(scalar*100+.5);return 0;}
static H setMute(P self,int value,P context){muted=value;return 0;}
OBJ(output,0,0,0,0,setVolume,0,getVolume,0,0,0,0,setMute,getMute)
static H activate(P self,unsigned *id,unsigned ctx,P args,P *out){if(*id!=0x5cdf2c82)return -1; *out=&output;add(*out);return 0;}
OBJ(device,activate)
static H defaultDevice(P self,int flow,int role,P *out){ if(noaudio)return -1; *out=&device; add(*out);return 0;}
OBJ(enumerator,0,defaultDevice)
int CoCreateInstance(unsigned *cls,P outer,unsigned ctx,unsigned *id,P *res){
    ++poll;
    if(cls[0]!=0xbcde0395||id[0]!=0xa95664d2)return -1;
    *res=&enumerator; add(*res); return 0;
}
