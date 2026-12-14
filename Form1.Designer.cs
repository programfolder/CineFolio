namespace MovieManager;

partial class Form1
{
    private System.ComponentModel.IContainer components = null;
    private Microsoft.Web.WebView2.WinForms.WebView2 webView = null!;
    private System.Windows.Forms.Label loading = null!;

    protected override void Dispose(bool disposing)
    {
        if (disposing && components != null) components.Dispose();
        base.Dispose(disposing);
    }

    private void InitializeComponent()
    {
        this.components = new System.ComponentModel.Container();
        this.webView = new Microsoft.Web.WebView2.WinForms.WebView2();
        this.SuspendLayout();
        //
        // webView
        //
        this.webView.Dock = System.Windows.Forms.DockStyle.Fill;
        this.webView.Location = new System.Drawing.Point(0, 0);
        this.webView.Name = "webView";
        this.webView.Size = new System.Drawing.Size(1400, 860);
        this.webView.TabIndex = 0;
        this.webView.DefaultBackgroundColor = System.Drawing.Color.FromArgb(247, 248, 250);
        //
        // loading（WebView2 启动期间的提示，初始化完成后隐藏）
        //
        this.loading = new System.Windows.Forms.Label();
        this.loading.Dock = System.Windows.Forms.DockStyle.Fill;
        this.loading.Text = "正在加载电影库…";
        this.loading.TextAlign = System.Drawing.ContentAlignment.MiddleCenter;
        this.loading.BackColor = System.Drawing.Color.FromArgb(247, 248, 250);
        this.loading.ForeColor = System.Drawing.Color.FromArgb(100, 106, 115);
        this.loading.Font = new System.Drawing.Font("Microsoft YaHei", 16F);
        //
        // Form1
        //
        this.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Font;
        this.ClientSize = new System.Drawing.Size(1500, 900);
        this.StartPosition = System.Windows.Forms.FormStartPosition.CenterScreen;
        this.Controls.Add(this.webView);
        this.Controls.Add(this.loading);
        this.loading.BringToFront();
        this.Name = "Form1";
        this.Text = "本地电影管理器";
        this.WindowState = System.Windows.Forms.FormWindowState.Normal;
        this.MinimumSize = new System.Drawing.Size(900, 600);
        this.Load += new System.EventHandler(this.Form1_Load);
        this.ResumeLayout(false);
    }
}
