package io.github.hecurc.lumastudio;

import android.Manifest;
import android.app.*;
import android.bluetooth.*;
import android.bluetooth.le.*;
import android.content.pm.PackageManager;
import android.graphics.Color;
import android.graphics.drawable.GradientDrawable;
import android.os.*;
import android.view.*;
import android.widget.*;
import java.util.*;

public class Remote extends Activity {
    private final Handler ui=new Handler(Looper.getMainLooper());
    private final Map<String,BluetoothDevice> found=new LinkedHashMap<>();
    private final ArrayDeque<byte[]> commands=new ArrayDeque<>();
    private BluetoothLeScanner scanner;
    private BluetoothGatt link;
    private BluetoothGattCharacteristic channel;
    private boolean busy, scanning, alive=true;
    private byte[] pending;
    private TextView state;
    private Button connect;
    private View swatch;
    private SeekBar level, speed;
    private int base=0xff972fff, mode;
    private long start, sent;
    private static final int[] Y21={0xff4700ff,0xfffd109e,0xff7712ff,0xff00cfff,0xff7114ff,0xffff2076};

    private int dp(int n){return Math.round(getResources().getDisplayMetrics().density*n);}
    private GradientDrawable tile(int color){
        GradientDrawable d=new GradientDrawable();
        d.setColor(color); d.setCornerRadius(dp(16)); return d;
    }
    private LinearLayout box(boolean row){
        LinearLayout v=new LinearLayout(this);
        v.setOrientation(row?LinearLayout.HORIZONTAL:LinearLayout.VERTICAL);
        return v;
    }
    private TextView text(LinearLayout root,String s,int size){
        TextView t=new TextView(this);
        t.setText(s);t.setTextColor(0xffe5d8ff);t.setTextSize(size);t.setPadding(0,dp(10),0,dp(9));root.addView(t);return t;
    }
    private Button button(LinearLayout parent,String title,Runnable action){
        Button b=new Button(this);
        b.setText(title); b.setTextSize(15); b.setAllCaps(false); b.setTextColor(0xffebdeff);
        b.setBackground(tile(0xff30293f)); b.setOnClickListener(v->action.run());
        boolean row=parent.getOrientation()==LinearLayout.HORIZONTAL;
        LinearLayout.LayoutParams lp=new LinearLayout.LayoutParams(row?0:-1,dp(49),row?1:0);
        lp.setMargins(dp(3),dp(5),dp(3),dp(5)); parent.addView(b,lp);return b;
    }
    interface Change {void update(int n);}
    private SeekBar slider(LinearLayout root,String title,int min,int max,int initial,Change action){
        TextView label=text(root,title+"   ·   "+initial,15);
        SeekBar bar=new SeekBar(this);
        bar.setMax(max);bar.setMin(min);bar.setProgress(initial);
        bar.setOnSeekBarChangeListener(new SeekBar.OnSeekBarChangeListener(){
            public void onProgressChanged(SeekBar b,int n,boolean user){
                label.setText(title+"   ·   "+n); if(user)action.update(n);
            }
            public void onStartTrackingTouch(SeekBar b){}
            public void onStopTrackingTouch(SeekBar b){}
        });
        root.addView(bar,-1,dp(38));return bar;
    }
    @Override public void onCreate(Bundle bundle){
        super.onCreate(bundle);
        ScrollView scroll=new ScrollView(this); scroll.setBackgroundColor(0xff101015);
        LinearLayout root=box(false);scroll.addView(root);
        root.setOnApplyWindowInsetsListener((v,insets)->{
            android.graphics.Insets safe=insets.getInsets(WindowInsets.Type.systemBars()|WindowInsets.Type.displayCutout());
            v.setPadding(dp(20)+safe.left,dp(12)+safe.top,dp(20)+safe.right,dp(30)+safe.bottom);return insets;
        });
        setContentView(scroll);
        text(root,"///  LUMA   /   MOBILE",25).setTextColor(0xffc7a7ff);
        state=text(root,"ELK-BLEDOM   ·   Отключено",15);
        connect=button(root,"Найти ленту",this::search);
        LinearLayout power=box(true);root.addView(power);
        button(power,"Вкл",()->power(true));button(power,"Выкл",()->power(false));
        swatch=new View(this);root.addView(swatch,-1,dp(94));color(base);
        slider(root,"Оттенок",0,359,270,n->{mode=0;base=Color.HSVToColor(new float[]{n,1,1});color(base);});
        level=slider(root,"Яркость, %",1,100,60,this::brightness);
        LinearLayout a=box(true),b=box(true);root.addView(a);root.addView(b);
        button(a,"Цвет",()->effect(0));button(a,"2021",()->effect(1));
        button(b,"Радуга",()->effect(2));button(b,"Дыхание",()->effect(3));
        speed=slider(root,"Длина цикла, с",4,60,12,n->{});
    }
    private void effect(int next){mode=next;start=SystemClock.elapsedRealtime(); if(mode==0)color(base);}
    private void color(int rgb){
        swatch.setBackground(tile(rgb));
        if(channel!=null)pending=new byte[]{126,7,5,3,(byte)Color.red(rgb),(byte)Color.green(rgb),(byte)Color.blue(rgb),16,-17};
    }
    private void brightness(int n){
        if(channel==null)return;
        commands.removeIf(p->p[2]==1);
        commands.add(new byte[]{126,4,1,(byte)n,-1,-1,-1,0,-17});
    }
    private void power(boolean on){
        if(channel==null){state.setText("Сначала подключи ленту");return;}
        commands.clear();pending=null;
        commands.add(new byte[]{126,4,4,(byte)(on?240:0),0,(byte)(on?1:0),-1,0,-17});
        if(on){brightness(level.getProgress());color(base);}else mode=0;
    }
    private boolean allowed(){
        return checkSelfPermission(Manifest.permission.BLUETOOTH_SCAN)==PackageManager.PERMISSION_GRANTED &&
               checkSelfPermission(Manifest.permission.BLUETOOTH_CONNECT)==PackageManager.PERMISSION_GRANTED;
    }
    @Override public void onRequestPermissionsResult(int request,String[] permissions,int[] grants){
        super.onRequestPermissionsResult(request,permissions,grants);
        if(allowed())search();else state.setText("Разреши доступ к устройствам поблизости");
    }
    private void search(){
        if(link!=null){close("Отключено");return;}
        if(scanning)return;
        if(!allowed()){requestPermissions(new String[]{Manifest.permission.BLUETOOTH_SCAN,Manifest.permission.BLUETOOTH_CONNECT},1);return;}
        BluetoothAdapter adapter=getSystemService(BluetoothManager.class).getAdapter();
        if(adapter==null || (scanner=adapter.getBluetoothLeScanner())==null){state.setText("Включи Bluetooth");return;}
        found.clear();scanning=true;state.setText("Поиск…");
        scanner.startScan(null,new ScanSettings.Builder().setScanMode(ScanSettings.SCAN_MODE_LOW_LATENCY).build(),scan);
        ui.postDelayed(finish,5200);
    }
    private final ScanCallback scan=new ScanCallback(){
        @Override public void onScanResult(int type,ScanResult r){
            if(!scanning || r.getScanRecord()==null)return;
            String name=r.getScanRecord().getDeviceName();
            if(name!=null && name.toUpperCase(Locale.ROOT).contains("BLEDOM")){
                String addr=r.getDevice().getAddress();
                found.put(name.trim()+" · "+addr.substring(addr.length()-5),r.getDevice());
            }
        }
        @Override public void onScanFailed(int error){scanning=false;state.setText("Ошибка поиска "+error);}
    };
    private void stopScan(){
        if(scanning && allowed())scanner.stopScan(scan);
        scanning=false;ui.removeCallbacks(finish);
    }
    private final Runnable finish=()->{
        if(!scanning || !alive)return;
        stopScan();state.setText("Найдено устройств: "+found.size());
        if(found.isEmpty()){state.setText("Лента не найдена. Отключи её от ПК.");return;}
        String[] keys=found.keySet().toArray(new String[0]);
        new AlertDialog.Builder(this).setTitle("Выбери ленту").setItems(keys,(d,i)->{
            state.setText("Подключение…");connect.setText("Отключиться");
            link=found.get(keys[i]).connectGatt(this,false,this.callbacks,BluetoothDevice.TRANSPORT_LE);
            BluetoothGatt attempt=link;
            ui.postDelayed(()->{if(attempt==link && channel==null)close("Нет ответа от ленты");},15000);
        }).show();
    };
    private static UUID uuid(String code){return UUID.fromString("0000"+code+"-0000-1000-8000-00805f9b34fb");}
    private final BluetoothGattCallback callbacks=new BluetoothGattCallback(){
        @Override public void onConnectionStateChange(BluetoothGatt g,int code,int status){
            ui.post(()->{
                if(g!=link)return;
                if(code!=0 || status==BluetoothProfile.STATE_DISCONNECTED)close("Соединение закрыто");
                else if(status==BluetoothProfile.STATE_CONNECTED && !g.discoverServices())close("Нет доступа к сервисам");
            });
        }
        @Override public void onServicesDiscovered(BluetoothGatt g,int code){
            ui.post(()->{
                if(g!=link)return;
                for(String[] pair:new String[][]{{"fff0","fff3"},{"ffe5","ffe9"}}){
                    BluetoothGattService service=g.getService(uuid(pair[0]));
                    if(service==null)continue;
                    BluetoothGattCharacteristic c=service.getCharacteristic(uuid(pair[1]));
                    if(c==null || (c.getProperties()&12)==0)continue;
                    channel=c;mode=0;pending=null;state.setText("ELK-BLEDOM   ·   Подключено");return;
                }
                close("Нет канала BLEDOM");
            });
        }
        @Override public void onCharacteristicWrite(BluetoothGatt g,BluetoothGattCharacteristic c,int status){
            ui.post(()->{if(g==link){busy=false;if(status!=0) close("Ошибка записи "+status);}});
        }
    };
    private void close(String reason){
        BluetoothGatt old=link;link=null;
        if(old!=null && allowed()){old.disconnect();old.close();}
        busy=false;mode=0;channel=null;pending=null;commands.clear();
        state.setText(reason);connect.setText("Найти ленту");
    }
    @SuppressWarnings("deprecation")
    private void update(){
        long now=SystemClock.elapsedRealtime();
        double t=((now-start)/(1000.0*speed.getProgress()))%1;
        if(mode==1){
            double x=t*6;int i=(int)x;
            float k=(float)((1-Math.cos(Math.PI*(x-i)))/2);
            color((Integer)new android.animation.ArgbEvaluator().evaluate(k,Y21[i],Y21[(i+1)%6]));
        }else if(mode==2)color(Color.HSVToColor(new float[]{(float)(360*t),1,1}));
        else if(mode==3){
            double k=0.58-0.41*Math.cos(2*Math.PI*t);
            color(Color.rgb((int)(Color.red(base)*k),(int)(Color.green(base)*k),(int)(Color.blue(base)*k)));
        }
        if(channel==null)return;
        if(busy){if(now-sent>3000)close("Лента не отвечает");return;}
        byte[] packet=commands.poll();
        if(packet==null){packet=pending;pending=null;}
        if(packet==null)return;
        int type=(channel.getProperties()&4)!=0?BluetoothGattCharacteristic.WRITE_TYPE_NO_RESPONSE:BluetoothGattCharacteristic.WRITE_TYPE_DEFAULT;
        if(Build.VERSION.SDK_INT>=33)busy=link.writeCharacteristic(channel,packet,type)==BluetoothStatusCodes.SUCCESS;
        else{channel.setWriteType(type);channel.setValue(packet);busy=link.writeCharacteristic(channel);}
        sent=now;
        if(!busy)close("Не удалось отправить команду");
    }
    private final Runnable tick=new Runnable(){public void run(){
        try {update();} catch(SecurityException e){close("Нужен доступ к Bluetooth");}
        ui.postDelayed(this,100);
    }};
    @Override protected void onStart(){super.onStart();ui.post(tick);}
    @Override protected void onStop(){ui.removeCallbacks(tick);stopScan();super.onStop();}
    @Override protected void onDestroy(){alive=false;ui.removeCallbacksAndMessages(null);close("Отключено");super.onDestroy();}
}