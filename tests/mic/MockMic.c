#define _POSIX_C_SOURCE 200809L
#include <stdint.h>
#include <stdlib.h>
#include <stdatomic.h>
#include <string.h>
#include <time.h>

// Synthetic Core Audio ABI for the Mono test build only. No audio devices.
typedef void *P;
typedef struct { P *slots; int index; } Object;
typedef struct { uint32_t first; uint16_t second, third; uint8_t tail[8]; } Guid;
static const Guid cls = {0xbcde0395,0xe52f,0x467c,{0x8e,0x3d,0xc4,0x57,0x92,0x91,0x69,0x2e}};
static const Guid iid = {0xa95664d2,0x9614,0x4f35,{0xa7,0x46,0xde,0x8d,0xb6,0x36,0x17,0xe6}};
static const Guid vol = {0x5cdf2c82,0x841e,0x4546,{0x97,0x22,0x0c,0xf7,0x40,0x78,0x22,0x9a}};
static atomic_int refs, inits, writes, reads, begun, invalid, held, mode, mic, muted[2];
static atomic_int afterRead=-1, afterWrite=-1;

int Refs(void){return refs;}
int Inits(void){return inits;}
int Writes(void){return writes;}
int Reads(void){return reads;}
int Begun(void){return begun;}
int Invalid(void){return invalid;}
int Mute(int i){return muted[i];}
void Device(int i){mic=i;}
void SwitchAfterRead(int i){afterRead=i;}
void SwitchAfterWrite(int i){afterWrite=i;}
void External(int i,int state){muted[i]=state;}
void Hold(int n){held=n;}
void Fail(int n){mode=n;}

static int bad(void){++invalid;return -1;}
static int release(Object *o){(void)o;--refs;return 1;}
static int give(Object *o,P *out){++refs; *out=o;return 0;}
static int setMute(Object *o,int value,P context){
    if (context || (value!=0 && value!=1)) return bad();
    ++writes;
    if (mode==4) return -1;
    if (mode!=5) muted[o->index]=value;
    int next=atomic_exchange(&afterWrite,-1);
    if (next>=0)mic=next;
    return 0;
}
static int getMute(Object *o,int *out){
    ++reads;
    struct timespec gap = {0, 1000000};
    while(held)nanosleep(&gap,NULL);
    if(mode==3)return -1;
    *out=muted[o->index];
    int next=atomic_exchange(&afterRead,-1);
    if(next>=0)mic=next;
    return 0;
}
// Other volume slots intentionally have no implementation.
static P controls[16] = {[2]=release,[14]=setMute,[15]=getMute};
static Object volume[2]={{controls,0},{controls,1}};
static int activate(Object *o,const Guid *id,unsigned ctx,P args,P *out){
    if (memcmp(id,&vol,sizeof vol) || ctx!=23 || args) return bad();
    if (mode==2)return -1;
    return give(&volume[o->index],out);
}
static int id(Object *o,P *out){
    if(mode==6)return -1;
    uint16_t *value=calloc(3,sizeof(uint16_t));
    if(!value)return -1;
    value[0]=0x041c;value[1]='0'+o->index;
    *out=value;
    return 0;
}
static P device[6]={[2]=release,[3]=activate,[5]=id};
static Object endpoints[2]={{device,0},{device,1}};
static int defaultEndpoint(Object *o,int flow,int role,P *out){
    (void)o;
    if(flow!=1 || role!=0)return bad();
    if(mode==1)return -1;
    return give(&endpoints[mic],out);
}
static P devices[5]={[2]=release,[4]=defaultEndpoint};
static Object enumerator={devices,-1};
int CoInitializeEx(P reserved,unsigned flags){
    ++begun;
    if (reserved || flags!=0)return bad();
    if(mode==7)return -1;
    ++inits;return 1; // S_FALSE also requires a matching CoUninitialize.
}
void CoUninitialize(void){--inits;}
int CoCreateInstance(const Guid *kind,P outer,unsigned ctx,const Guid *api,P *out){
    if(memcmp(kind,&cls,sizeof cls)||memcmp(api,&iid,sizeof iid)||outer||ctx!=23)return bad();
    if(mode==8)return -1;
    return give(&enumerator,out);
}
