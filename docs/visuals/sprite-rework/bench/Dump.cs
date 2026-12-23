using System.Text.Json; using Fleetwright.Shipgen; using Fleetwright.Shipgen.Render;
var o=new JsonSerializerOptions{IncludeFields=true,NumberHandling=System.Text.Json.Serialization.JsonNumberHandling.AllowNamedFloatingPointLiterals};
foreach(var p in args.Skip(1)){
 var d=Design.Load(p); var ship=ShipDesign.Build(d); var v=TopView.Of(ship);
 var dir=Path.Combine(args[0],d.Id!); Directory.CreateDirectory(Path.Combine(dir,"turrets"));
 var sp=ShipSprites.Build(ship,10,5);
 File.WriteAllText(Path.Combine(dir,"hull.svg"),SvgWriter.Write(sp.Hull));
 File.WriteAllText(Path.Combine(dir,"height.svg"),SvgWriter.Write(sp.Height)); foreach(var(t,s) in sp.Turrets) File.WriteAllText(Path.Combine(dir,"turrets",t+".svg"),SvgWriter.Write(s));
 var pal=Looks.Palette(d); var sh=Looks.Shapes(d);
 object L(IEnumerable<Pt> q)=>q.Select(a=>new[]{a.X,a.Y});
 var j=new{ id=d.Id,name=d.Name,look=Looks.LookOf(d),turretLook=Looks.TurretLook(d),deckM=v.DeckM,knuckle=v.KnuckleM,L=v.Hull.L,B=v.Hull.B,
  wlz=ship.Hitboxes.Vertical.Waterline, bow=v.Hull.Bow, stern=v.Hull.Stern, wl=Enumerable.Range(0,241).Select(i=>{double x=-v.Hull.L/2+v.Hull.L*i/240; return new[]{x,ship.Hitboxes.HullForm.HalfWidth(x,ship.Hitboxes.Vertical.Waterline),v.Deck.HalfWidth(x),v.Hull.HalfWidth(x)};}),
  hull=L(v.Hull.Points(0)),deck=L(v.Deck.Points(0)),
  raised=v.RaisedDecks.Select(r=>new{r.X0,r.X1,r.Levels,r.Top,outline=L(r.Outline)}),
  blocks=v.Blocks.Select(b=>new{b.Id,b.X0,b.X1,b.Y,b.W,b.Rf,b.Rb,b.Level,b.Top,outline=L(b.Outline),rf=b.Director?.RangefinderM,dir=b.Director!=null}),
  funnels=v.Funnels.Select(f=>new{f.X,f.Y,f.L,f.W,f.Pipes,f.Top,outline=L(f.Outline)}),
  masts=v.Masts.Select(m=>new{m.Id,m.X,m.Y,m.R,m.Top,m.Yard,m.Kind,m.Booms,tops=m.Tops.Select(t=>new[]{t.R,t.Base,t.Top})}),
  aa=v.AaMounts.Select(a=>new{a.Type,a.X,a.Y,a.Dir,a.R,a.Top}),
  lights=v.Searchlights.Select(l=>new{l.X,l.Y,l.R,l.Top}),
  barb=v.Barbettes.Select(b=>new[]{b.X,b.Y,b.R,b.Top}), ct=v.ConningTower,
  casings=v.Casings.Select(c=>new{c.Top,outline=L(c.Outline)}),
  flight=v.FlightDeck!=null,
  mounts=sp.Meta.Mounts.Select(m=>new{m.Id,m.Type,x=m.PosM[0],y=m.PosM[1],m.RestDeg,m.Z,m.TopM,m.Mount}),
  types=v.TurretTypes.ToDictionary(k=>k.Key,k=>{var t=k.Value;var G=Geometry.TurretShapesOf(t);return new{t.R,t.Shape,t.Barrels,t.BarrelLen,t.BarrelW,t.Spacing,t.CalibreMm,t.RangefinderM,h=Geometry.TurretHeight(t),shown=Geometry.BarrelShown(t),reach=Geometry.TurretReach(t),hbody=L(G.Body??[]),hparts=(G.Parts??[]).Select(q=>L(q)),rc=t.Shape=="casemate"?Geometry.CasemateShieldR(t.R,t.Barrels,t.Spacing,t.BarrelW):0,body=L(t.Shape=="bb"&&Looks.TurretLook(d)!="standard"?TurretArt.LookTurretBody(Looks.TurretLook(d),t.R,t.RangefinderM??0).Body:G.Body??[]),parts=(t.Shape=="bb"&&Looks.TurretLook(d)!="standard"?TurretArt.LookTurretBody(Looks.TurretLook(d),t.R,t.RangefinderM??0).Parts:G.Parts??[]).Select(q=>L(q)),barrels=G.Barrels?.Select(q=>L(q))};}),
  dazzle=(sh.Dazzle==true&&pal.Has("camo")?DazzleScheme.Of(v.Id,v.Deck.L,v.Hull.B,pal.Colours("camo")).Plan():new()).Select(q=>new{pts=L(q.Item1),col=q.Item2}),
  clutter=sp.Clutter,dress=ship.Dressing,shapes=sh,
  pal=pal.Paints.ToDictionary(k=>k.Key,k=>k.Value.Colours)};
 File.WriteAllText(Path.Combine(dir,"view.json"),JsonSerializer.Serialize(j,o)); Console.WriteLine($"{d.Id} L{v.Hull.L} {j.look} {j.turretLook}");
}
