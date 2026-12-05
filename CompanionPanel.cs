using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.GameInput;
using Terraria.UI;

namespace PhantomCompanions
{
    public static partial class Squad
    {
        private static readonly FieldInfo layerField = typeof(Main).GetField("_gameInterfaceLayers", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly LegacyGameInterfaceLayer rosterLayer = new LegacyGameInterfaceLayer("Phantom: Equipment", DrawRoster, InterfaceScaleType.UI);
        private static readonly Color ink = new Color(20,29,46,245), inset = new Color(35,49,67), edge = new Color(76,103,126), accent = new Color(133,226,211);
        private static readonly string[] gearLabels = {"武器","头盔","胸甲","护腿","饰品","饰品","饰品","饰品","饰品","弹药"};
        private static readonly int[] gearOrder = {0,1,2,3,9,4,5,6,7,8};
        private static int opened = -1, sourceSlot;
        private static Ally inactivePage;
        private static Texture2D panelPixel;
        private static Item[] sourceItems;
        private static Item sourceItem;
        private static bool leftWasDown, rightWasDown, panelFailed;
        private static float scale;
        private static int originX, originY;

        private static void ClosePanel() { opened = -1; inactivePage = null; sourceItems = null; sourceItem = null; }

        private static void OpenPanel(int number)
        {
            if (owner.dead || Main.mapFullscreen || Main.ingameOptionsWindow || owner.chest != -1 || !Main.mouseItem.IsAir)
            {
                Say("请先关闭地图或容器，并放下鼠标上的物品。");
                return;
            }
            if (Main.playerInventory) owner.ToggleInv();
            ClosePanel();
            opened = number;
            inactivePage = new Ally { Number = number, Chest = ChestFor(number) };
            panelFailed = false;
            leftWasDown = Main.mouseLeft;
            Capture();
        }

        private static void AttachPanel()
        {
            if (panelFailed) return;
            var layers = (List<GameInterfaceLayer>)layerField.GetValue(Main.instance);
            if (layers != null && !layers.Contains(rosterLayer))
            {
                int at = layers.FindIndex(l => l.Name == "Vanilla: Mouse Text");
                if (at >= 0) layers.Insert(at, rosterLayer);
            }
            if (opened >= 0)
            {
                if (owner.dead || Main.playerInventory || Main.mapFullscreen || Main.ingameOptionsWindow || Main.hideUI) ClosePanel();
                else { owner.mouseInterface = true; owner.delayUseItem = true; }
            }
        }

        private static Rectangle R(int x,int y,int w,int h)
        {
            return new Rectangle(originX+(int)(x*scale),originY+(int)(y*scale),Math.Max(1,(int)(w*scale)),Math.Max(1,(int)(h*scale)));
        }
        private static void Fill(Rectangle r, Color c)
        {
            GraphicsDevice device = Main.spriteBatch.GraphicsDevice;
            if (panelPixel == null || panelPixel.IsDisposed || panelPixel.GraphicsDevice != device)
            {
                if (panelPixel != null && !panelPixel.IsDisposed) panelPixel.Dispose();
                panelPixel = new Texture2D(device,1,1);
                panelPixel.SetData(new Color[] {Color.White});
            }
            Main.spriteBatch.Draw(panelPixel,r,c);
        }
        private static void Frame(Rectangle r, Color background, Color border)
        {
            Fill(r,border);
            r.Inflate(-1,-1);
            Fill(r,background);
        }
        private static void Text(string s, int x,int y,float size,Color c)
        {
            Rectangle r = R(x,y,1,1);
            Utils.DrawBorderString(Main.spriteBatch,s,new Vector2(r.X,r.Y),c,size*scale);
        }
        private static bool Over(Rectangle r) { return r.Contains(Main.mouseX,Main.mouseY) && !PlayerInput.IgnoreMouseInterface; }
        private static void Capture() { owner.mouseInterface=true; owner.delayUseItem=true; }

        private static bool DrawRoster()
        {
            try { DrawRosterContent(); }
            catch (Exception e)
            {
                panelFailed=true;
                ClosePanel();
                Say("伙伴面板已关闭，请查看 PhantomCompanions-UI.log。");
                File.AppendAllText(Path.Combine(Main.SavePath,"PhantomCompanions-UI.log"),DateTime.Now+" "+e+Environment.NewLine);
            }
            return true;
        }

        private static void DrawRosterContent()
        {
            bool left = Main.mouseLeft && !leftWasDown && Main.instance.IsActive;
            bool right = Main.mouseRight && !rightWasDown && Main.instance.IsActive;
            leftWasDown = Main.mouseLeft;
            rightWasDown = Main.mouseRight;
            if (panelFailed || Main.netMode != 0 || Main.gameMenu || Main.mapFullscreen || Main.ingameOptionsWindow || Main.hideUI ||
                owner == null || owner != Main.LocalPlayer || owner.dead || owner.sign >= 0 || owner.talkNPC >= 0 || Main.drawingPlayerChat) return;
            int count=0;
            foreach(Ally a in allies) if(a!=null) count++;
            scale = Math.Min(1f, (Main.screenWidth-12f)/710f);
            originX=(Main.screenWidth-(int)((78+count*42)*scale))/2;
            originY=Main.screenWidth < 950 ? (int)(58*scale) : 6;
            Frame(R(0,0,78+count*42,40),ink,edge);
            Text("随从 "+count+"/"+allies.Length,6,9,.75f,Color.White);
            int n=0;
            for(int i=0;i<allies.Length;i++)
            {
                Ally a=allies[i];
                if(a==null) continue;
                Rectangle tile=R(76+n++*42,2,38,36);
                bool hover=Over(tile);
                Frame(tile,inset,i==opened || hover ? accent : edge);
                Main.PlayerRenderer.DrawPlayerHead(Main.Camera,a.Body,new Vector2(tile.Center.X,tile.Center.Y),1f,.92f*scale,Color.Transparent);
                if(hover)
                {
                    Capture();
                    if(left && Main.mouseItem.IsAir)
                    {
                        if(opened==i) ClosePanel(); else OpenPanel(i);
                        left=false;
                    }
                }
            }
            if(opened<0 || Main.playerInventory) return;
            if(Main.keyState.IsKeyDown(Keys.Escape)) { ClosePanel(); return; }
            if(right) sourceItems=null;
            int top=originY+(int)(43*scale);
            scale=Math.Min(scale,Math.Max(.2f,(Main.screenHeight-top-6f)/331f));
            originX=(Main.screenWidth-(int)(710*scale))/2;
            originY=Math.Max(top,(Main.screenHeight-(int)(331*scale))/2);
            Ally active=allies[opened] ?? inactivePage;
            Item[] gear=Gear(active);
            if(sourceItems!=null && ((sourceItems!=owner.inventory && sourceItems!=gear) || sourceItems[sourceSlot]!=sourceItem || sourceItem.IsAir)) sourceItems=null;
            Capture();
            Frame(R(0,0,710,331),ink,edge);
            Text(Name(opened)+" · 装备与背包",12,7,.97f,Color.White);
            string vitals=active.Body==null ? "未召唤" : active.AwaitingRespawn ?
                "复活倒计时 "+((active.Body.respawnTimer+59)/60)+" 秒" : active.Mode+"   生命 "+active.Body.statLife+"/"+active.Body.statLifeMax2;
            Text(vitals,220,11,.68f,accent);
            Rectangle prev=R(505,6,34,27), next=R(599,6,34,27);
            Frame(prev,inset,Over(prev)?accent:edge);
            Frame(next,inset,Over(next)?accent:edge);
            Text("<",517,9,.78f,Color.White);
            Text((opened+1)+" / "+allies.Length,548,10,.70f,Color.White);
            Text(">",610,9,.78f,Color.White);
            if(left && (Over(prev)||Over(next)))
            {
                OpenPanel((opened+(Over(prev)?-1:1)+allies.Length)%allies.Length);
                return;
            }
            Rectangle close=R(654,6,46,27);
            Frame(close,inset,Over(close)?accent:edge);
            Text("关闭",662,10,.68f,Color.White);
            if(Over(close) && left) { ClosePanel(); return; }
            Fill(R(10,39,690,1),edge);
            Text("你的物品栏",12,48,.82f,accent);
            Text(gear==packs[opened] ? "伙伴装备" : "伙伴装备 · 已绑定装备箱",370,48,.82f,accent);
            string hoverText=null;
            for(int i=0;i<50;i++) DrawCell(active,owner.inventory,i,12+(i%10)*34,78+(i/10)*34,32,null,left,ref hoverText);
            for(int k=0;k<gearOrder.Length;k++)
            {
                int slot=gearOrder[k];
                int x=370+(k%5)*64, y=77+(k/5)*41;
                DrawCell(active,gear,slot,x,y,34,gearLabels[slot],left,ref hoverText);
                Text(gearLabels[slot],x+36,y+9,.57f,Color.LightGray);
            }
            Text("伙伴背包",370,160,.77f,accent);
            for(int i=10;i<Math.Min(40,gear.Length);i++) DrawCell(active,gear,i,370+((i-10)%10)*33,184+((i-10)/10)*33,31,null,left,ref hoverText);
            Text("先点物品，再点目标格。右键取消选择。",12,255,.74f,Color.LightGray);
            Fill(R(10,292,690,1),edge);
            string status=hoverText ?? (sourceItems==null ? "" : "已选："+sourceItem.AffixName());
            if(status.Length>50) status=status.Substring(0,50)+"…";
            Text(status,12,302,.8f,Color.White);
        }

        private static void DrawCell(Ally a,Item[] slots,int i,int x,int y,int width,string label,bool click,ref string hoverText)
        {
            Rectangle r=R(x,y,width,width);
            Item item=slots[i];
            if(item==null) slots[i]=item=new Item();
            bool hover=Over(r);
            bool selected=slots==sourceItems && i==sourceSlot;
            Frame(r,selected ? new Color(49,88,88) : inset,hover||selected ? accent : edge);
            if(!item.IsAir)
            {
                ItemSlot.DrawItemIcon(item,0,Main.spriteBatch,new Vector2(r.Center.X,r.Center.Y),1f,(width-5)*scale,Color.White);
                if(item.stack>1) Text(item.stack.ToString(),x+1,y+width-14,.57f,Color.White);
            }
            if(!hover) return;
            hoverText=item.IsAir ? label ?? "空格" : item.AffixName()+(item.stack>1?" × "+item.stack:"");
            if(!click) return;
            if(sourceItems==null)
            {
                if(!item.IsAir) { sourceItems=slots; sourceSlot=i; sourceItem=item; }
            }
            else if(selected) sourceItems=null;
            else if(owner.itemAnimation>0 && ((slots==owner.inventory && i==owner.selectedItem)||(sourceItems==owner.inventory && sourceSlot==owner.selectedItem)))
                Say("请等当前物品使用完毕再移动。");
            else if(Transfer(a,sourceItems,sourceSlot,slots,i)) sourceItems=null;
            else Say("这个格子不能放入所选物品，或同类物品已经堆满。");
        }
    }
}
